using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Glut.Core
{
    /// <summary>
    /// Befehle im Terminal, z. B. „glut region“. Läuft Glut schon, reicht der zweite Start den Befehl weiter.
    /// Aufnahmen ohne Auswahl (Fenster, ganzer Bildschirm, verzögert) fehlen bewusst: Sonst könnte ein anderes Programm
    /// oder eine KI mit Terminalzugriff den Bildschirm ohne Zutun des Nutzers aufnehmen und über den MCP-Server lesen.
    /// Aus demselben Grund fehlen das Öffnen der Zwischenablage und der Schritt-Rekorder.
    /// </summary>
    public static class AppCommands
    {
        public const string Settings = "settings";
        public const string Quit = "quit";
        /// <summary>Zweiter Start ohne Befehl, z. B. über das Startmenü.</summary>
        public const string Show = "show";

        /// <summary>Befehl im Terminal → Aktion in Glut.</summary>
        private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
        {
            ["region"] = Actions.Region,
            ["ai"] = Actions.Claude,
            ["ocr"] = Actions.Ocr,
            ["pin"] = Actions.Pin,
            ["scroll"] = Actions.Scroll,
            ["history"] = Actions.History,
            [Settings] = Settings,
            [Quit] = Quit,
        };

        /// <summary>Liest die Startparameter. false = unbekannt, dann die Hilfe zeigen. Ohne Parameter ist command null.</summary>
        public static bool TryParse(string[] args, out string command)
        {
            command = null;
            if (args.Length == 0) return true;
            return args.Length == 1 && Known.TryGetValue(args[0], out command);
        }

        /// <summary>Darf dieser Befehl von einem anderen Prozess kommen?</summary>
        public static bool IsAllowed(string command) => command == Show || Known.ContainsValue(command);

        public static string Help => Lang.T("Befehle:", "Commands:") + "\n\n" + string.Join("\n", Known.Select(k => $"glut {k.Key}  –  {Describe(k.Value)}"));

        private static string Describe(string command) => command switch
        {
            Settings => Lang.T("Einstellungen öffnen", "Open settings"),
            Quit => Lang.T("Glut beenden", "Quit Glut"),
            _ => Actions.Label(command)
        };

        /// <summary>Reicht den Befehl an das laufende Glut weiter. false, wenn es nicht antwortet oder ablehnt.</summary>
        public static bool TrySend(string command, string pipeName = McpBridge.PipeName)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                pipe.Connect(3000);
                // Nur der gerade gestartete Prozess darf Fenster nach vorn holen; das Recht geht an das laufende Glut
                if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid)) AllowSetForegroundWindow(pid);
                pipe.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { cmd = McpBridge.AppCommand, mode = command }) + "\n"));
                pipe.Flush();
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                using var reply = JsonDocument.Parse(reader.ReadLine() ?? "{}");
                return reply.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
            }
            catch (Exception ex) { Log.Error("Befehl weitergeben", ex); return false; }
        }

        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint processId);
    }
}
