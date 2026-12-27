using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace Glut.Core
{
    /// <summary>Eine Tastenkombination: Modifikatoren (MOD_*) plus virtueller Tastencode.</summary>
    public class HotkeyBinding
    {
        public uint Modifiers { get; set; }
        public uint Key { get; set; }

        public HotkeyBinding() { }
        public HotkeyBinding(uint modifiers, uint key) { Modifiers = modifiers; Key = key; }

        public bool IsEmpty => Key == 0;

        public bool SameAs(HotkeyBinding other) =>
            other != null && !IsEmpty && Modifiers == other.Modifiers && Key == other.Key;

        public HotkeyBinding Clone() => new HotkeyBinding(Modifiers, Key);

        public override string ToString()
        {
            if (IsEmpty) return "—";
            var parts = new List<string>();
            if ((Modifiers & Native.MOD_CONTROL) != 0) parts.Add("Strg");
            if ((Modifiers & Native.MOD_SHIFT) != 0) parts.Add("Umschalt");
            if ((Modifiers & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((Modifiers & Native.MOD_WIN) != 0) parts.Add("Win");
            parts.Add(KeyName(Key));
            return string.Join("+", parts);
        }

        public static string KeyName(uint vk)
        {
            var key = KeyInterop.KeyFromVirtualKey((int)vk);
            if (key >= System.Windows.Input.Key.D0 && key <= System.Windows.Input.Key.D9) return ((int)(key - System.Windows.Input.Key.D0)).ToString();
            if (key >= System.Windows.Input.Key.NumPad0 && key <= System.Windows.Input.Key.NumPad9) return "Num" + (int)(key - System.Windows.Input.Key.NumPad0);
            return key switch
            {
                System.Windows.Input.Key.Snapshot => "Druck",
                System.Windows.Input.Key.Space => "Leertaste",
                System.Windows.Input.Key.Return => "Eingabe",
                System.Windows.Input.Key.Escape => "Esc",
                System.Windows.Input.Key.Back => "Rücktaste",
                System.Windows.Input.Key.Delete => "Entf",
                System.Windows.Input.Key.Insert => "Einfg",
                System.Windows.Input.Key.Home => "Pos1",
                System.Windows.Input.Key.End => "Ende",
                System.Windows.Input.Key.PageUp => "BildAuf",
                System.Windows.Input.Key.PageDown => "BildAb",
                System.Windows.Input.Key.Pause => "Pause",
                System.Windows.Input.Key.Scroll => "Rollen",
                System.Windows.Input.Key.OemPlus => "+",
                System.Windows.Input.Key.OemMinus => "-",
                System.Windows.Input.Key.OemComma => ",",
                System.Windows.Input.Key.OemPeriod => ".",
                _ => key.ToString()
            };
        }
    }

    public class PromptTemplate
    {
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public HotkeyBinding Hotkey { get; set; } = new HotkeyBinding();
    }

    /// <summary>Feste Aktionen, die einen Hotkey bekommen können.</summary>
    public static class Actions
    {
        public const string Region = "region";
        public const string Window = "window";
        public const string Fullscreen = "fullscreen";
        public const string Claude = "claude";
        public const string Ocr = "ocr";
        public const string Delayed = "delayed";

        public static readonly (string Id, string Label)[] All =
        {
            (Region, "Bereich aufnehmen"),
            (Window, "Aktives Fenster aufnehmen"),
            (Fullscreen, "Ganzen Bildschirm aufnehmen"),
            (Claude, "Bereich → direkt an die KI"),
            (Ocr, "Bereich → Text erkennen"),
            (Delayed, "Verzögerte Aufnahme"),
        };

        public static string Label(string id) => All.FirstOrDefault(a => a.Id == id).Label ?? id;

        public static Dictionary<string, HotkeyBinding> Defaults() => new()
        {
            [Region] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x31),     // Strg+Umschalt+1
            [Window] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x32),     // Strg+Umschalt+2
            [Fullscreen] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x33), // Strg+Umschalt+3
            // Bewusst keine Buchstaben: Strg+Umschalt+C/T/D brauchen Browser und Terminals selbst
            [Claude] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x34),     // Strg+Umschalt+4
            [Ocr] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x35),        // Strg+Umschalt+5
            [Delayed] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x36),    // Strg+Umschalt+6
        };
    }

    public class AppSettings
    {
        public Dictionary<string, HotkeyBinding> Hotkeys { get; set; } = Actions.Defaults();
        public string SaveFolder { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Glut");
        public string Format { get; set; } = "png";
        public int JpegQuality { get; set; } = 90;
        public int DelaySeconds { get; set; } = 3;
        public bool CheckSensitiveBeforeSend { get; set; } = true;
        public bool RestoreClipboard { get; set; } = true;
        /// <summary>An welche KI „Senden“ geht (Id aus <see cref="AiTargets.Known"/> oder „custom“).</summary>
        public string AiTargetId { get; set; } = "claude";
        public string CustomAiName { get; set; } = "";
        public string CustomAiProcess { get; set; } = "";
        public string CustomAiTitle { get; set; } = "";
        public string CustomAiUrl { get; set; } = "";
        /// <summary>Darf Claude über den MCP-Server Screenshots abrufen bzw. anfordern?</summary>
        public bool AllowMcp { get; set; } = true;
        /// <summary>Längere Bildseite für Claude (Claude verkleinert größere Bilder ohnehin).</summary>
        public int McpMaxEdge { get; set; } = 1568;
        /// <summary>Vorlage für den Hotkey „direkt an Claude“; -1 = ohne Begleittext.</summary>
        public int DefaultTemplateIndex { get; set; } = -1;
        public List<PromptTemplate> Templates { get; set; } = DefaultTemplates();

        public static List<PromptTemplate> DefaultTemplates() => new()
        {
            new PromptTemplate { Name = "Fehler erklären", Text = "Erkläre mir diesen Fehler und wie ich ihn behebe:" },
            new PromptTemplate { Name = "Text übersetzen", Text = "Übersetze den Text auf diesem Screenshot ins Deutsche:" },
            new PromptTemplate { Name = "Was ist falsch?", Text = "Was ist auf diesem Screenshot falsch oder auffällig?" },
            new PromptTemplate { Name = "Design-Feedback", Text = "Gib mir kurzes, konkretes Design-Feedback zu diesem Screenshot:" },
        };

        // ---- Laden / Speichern ----
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glut");
        private static string FilePath => Path.Combine(Folder, "settings.json");
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
                    // Fehlende Aktionen (z. B. nach einem Update) mit Standard füllen
                    foreach (var kv in Actions.Defaults())
                        if (!s.Hotkeys.ContainsKey(kv.Key)) s.Hotkeys[kv.Key] = kv.Value;
                    s.Templates ??= DefaultTemplates();
                    if (string.IsNullOrWhiteSpace(s.AiTargetId)) s.AiTargetId = "claude";
                    foreach (var t in s.Templates) t.Hotkey ??= new HotkeyBinding();
                    return s;
                }
            }
            catch { /* kaputte Datei → Standardwerte */ }
            return new AppSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }

        public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json);
    }
}
