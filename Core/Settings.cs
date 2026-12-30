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
            if ((Modifiers & Native.MOD_CONTROL) != 0) parts.Add(Lang.T("Strg", "Ctrl"));
            if ((Modifiers & Native.MOD_SHIFT) != 0) parts.Add(Lang.T("Umschalt", "Shift"));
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
                System.Windows.Input.Key.Snapshot => Lang.T("Druck", "PrtSc"),
                System.Windows.Input.Key.Space => Lang.T("Leertaste", "Space"),
                System.Windows.Input.Key.Return => Lang.T("Eingabe", "Enter"),
                System.Windows.Input.Key.Escape => "Esc",
                System.Windows.Input.Key.Back => Lang.T("Rücktaste", "Backspace"),
                System.Windows.Input.Key.Delete => Lang.T("Entf", "Del"),
                System.Windows.Input.Key.Insert => Lang.T("Einfg", "Ins"),
                System.Windows.Input.Key.Home => Lang.T("Pos1", "Home"),
                System.Windows.Input.Key.End => Lang.T("Ende", "End"),
                System.Windows.Input.Key.PageUp => Lang.T("BildAuf", "PgUp"),
                System.Windows.Input.Key.PageDown => Lang.T("BildAb", "PgDn"),
                System.Windows.Input.Key.Pause => "Pause",
                System.Windows.Input.Key.Scroll => Lang.T("Rollen", "ScrLk"),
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
        public const string History = "history";
        public const string Pin = "pin";
        public const string Scroll = "scroll";
        public const string Clipboard = "clipboard";
        public const string Steps = "steps";

        public static (string Id, string Label)[] All => new[]
        {
            (Region, Lang.T("Bereich aufnehmen", "Capture region")),
            (Window, Lang.T("Aktives Fenster aufnehmen", "Capture active window")),
            (Fullscreen, Lang.T("Ganzen Bildschirm aufnehmen", "Capture full screen")),
            (Claude, Lang.T("Bereich → direkt an die KI", "Region → straight to the AI")),
            (Ocr, Lang.T("Bereich → Text erkennen", "Region → recognize text")),
            (Delayed, Lang.T("Verzögerte Aufnahme", "Delayed capture")),
            (History, Lang.T("Verlauf öffnen", "Open history")),
            (Pin, Lang.T("Bereich → anheften", "Region → pin on top")),
            (Scroll, Lang.T("Scrollaufnahme", "Scrolling capture")),
            (Steps, Lang.T("Schritt-Rekorder (Anleitung)", "Step recorder (guide)")),
            (Clipboard, Lang.T("Bild aus Zwischenablage öffnen", "Open image from clipboard")),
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
            [History] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x37),    // Strg+Umschalt+7
            [Pin] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x38),        // Strg+Umschalt+8
            [Scroll] = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x39),     // Strg+Umschalt+9
            [Steps] = new HotkeyBinding(),
            [Clipboard] = new HotkeyBinding(), // ab Werk frei: Strg+Umschalt+0 fängt Windows oft selbst ab
        };
    }

    public class AppSettings
    {
        /// <summary>Sprache der Oberfläche: „auto“ (wie Windows), „de“ oder „en“.</summary>
        public string Language { get; set; } = Lang.Auto;
        public Dictionary<string, HotkeyBinding> Hotkeys { get; set; } = Actions.Defaults();
        /// <summary>Der Hinweis auf störende Hotkeys kommt nur einmal, danach stehen sie nur noch in den Einstellungen.</summary>
        public bool HotkeyHintShown { get; set; }
        public string SaveFolder { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Glut");
        /// <summary>„png“, „jpg“, „webp“ oder „pdf“.</summary>
        public string Format { get; set; } = "png";
        /// <summary>Vorlage für Dateinamen, z. B. „Kunde_{datum}_{nr}“; leer = Vorgabe.</summary>
        public string FileNamePattern { get; set; } = "";
        public int JpegQuality { get; set; } = 90;
        public int DelaySeconds { get; set; } = 3;
        public bool CheckSensitiveBeforeSend { get; set; } = true;
        /// <summary>Eigene Begriffe (Namen, Kunden, Projekte), die wie sensible Daten behandelt werden.</summary>
        public List<string> SensitiveTerms { get; set; } = new();
        public bool RestoreClipboard { get; set; } = true;
        /// <summary>Einmal täglich bei GitHub nach einer neuen Version fragen? Bewusst aus, bis der Nutzer es einschaltet.</summary>
        public bool CheckForUpdates { get; set; }
        public DateTime? LastUpdateCheck { get; set; }
        /// <summary>Strichstärke im Editor: 0 = fein, 1 = mittel, 2 = kräftig.</summary>
        public int EditorSize { get; set; } = 1;
        /// <summary>Kreist eine neue Anleitung die Klicks ein? Merkt sich die letzte Wahl für alle Schritte.</summary>
        public bool GuideShowClicks { get; set; } = true;
        /// <summary>Zuletzt gewählte Farbe im Editor.</summary>
        public string EditorColor { get; set; } = "#F28C28";
        /// <summary>An welche KI „Senden“ geht (Id aus <see cref="AiTargets.Known"/> oder „custom“).</summary>
        public string AiTargetId { get; set; } = "claude";
        public string CustomAiName { get; set; } = "";
        public string CustomAiProcess { get; set; } = "";
        public string CustomAiTitle { get; set; } = "";
        public string CustomAiUrl { get; set; } = "";
        /// <summary>Darf Claude über den MCP-Server Screenshots abrufen bzw. anfordern?</summary>
        public bool AllowMcp { get; set; } = true;
        /// <summary>Darf Claude auch ältere Screenshots aus dem Verlauf sehen? Bewusst aus, bis der Nutzer es einschaltet.</summary>
        public bool AllowMcpHistory { get; set; }
        /// <summary>So viele Screenshots bleiben im Arbeitsspeicher; 1 = nur der letzte.</summary>
        public int HistorySize { get; set; } = 10;
        /// <summary>Längere Bildseite für Claude (Claude verkleinert größere Bilder ohnehin).</summary>
        public int McpMaxEdge { get; set; } = 1568;
        /// <summary>Vorlage für den Hotkey „direkt an Claude“; -1 = ohne Begleittext.</summary>
        public int DefaultTemplateIndex { get; set; } = -1;
        public List<PromptTemplate> Templates { get; set; } = DefaultTemplates();

        private static readonly ((string Name, string Text) De, (string Name, string Text) En)[] BuiltInTemplates =
        {
            (("Fehler erklären", "Erkläre mir diesen Fehler und wie ich ihn behebe:"), ("Explain error", "Explain this error and how to fix it:")),
            (("Text übersetzen", "Übersetze den Text auf diesem Screenshot ins Deutsche:"), ("Translate text", "Translate the text in this screenshot into English:")),
            (("Was ist falsch?", "Was ist auf diesem Screenshot falsch oder auffällig?"), ("What is wrong?", "What is wrong or unusual in this screenshot?")),
            (("Design-Feedback", "Gib mir kurzes, konkretes Design-Feedback zu diesem Screenshot:"), ("Design feedback", "Give me short, specific design feedback on this screenshot:")),
        };

        public static List<PromptTemplate> DefaultTemplates() => BuiltInTemplates
            .Select(b => Lang.IsEnglish ? b.En : b.De)
            .Select(b => new PromptTemplate { Name = b.Name, Text = b.Text }).ToList();

        /// <summary>Übersetzt mitgelieferte Vorlagen beim Sprachwechsel. Selbst geänderte Namen und Texte bleiben, wie sie sind.</summary>
        public void TranslateTemplates(bool toEnglish)
        {
            foreach (var t in Templates)
                foreach (var b in BuiltInTemplates)
                {
                    var (from, to) = toEnglish ? (b.De, b.En) : (b.En, b.De);
                    if (t.Name == from.Name) t.Name = to.Name;
                    if (t.Text == from.Text) t.Text = to.Text;
                }
        }

        // ---- Laden / Speichern ----
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glut");
        private static string FilePath => Path.Combine(Folder, "settings.json");
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        /// <summary>Gesetzt, wenn die Einstellungen beim Start unlesbar waren: hierhin wurde die alte Datei gelegt.</summary>
        public static string BrokenFile { get; private set; }

        /// <summary>Beim Laden gab es noch keine Einstellungen: Glut startet zum ersten Mal.</summary>
        public static bool FirstRun { get; private set; }

        public static AppSettings Load(string path = null)
        {
            path ??= FilePath;
            BrokenFile = null;
            FirstRun = !File.Exists(path);
            try
            {
                if (File.Exists(path))
                {
                    var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new AppSettings();
                    s.Hotkeys ??= Actions.Defaults();
                    Lang.Set(s.Language);
                    s.Templates ??= DefaultTemplates();
                    s.SensitiveTerms ??= new();
                    s.Format = ImageFiles.Clean(s.Format);
                    s.FileNamePattern ??= "";
                    if (string.IsNullOrWhiteSpace(s.AiTargetId)) s.AiTargetId = "claude";
                    foreach (var t in s.Templates) t.Hotkey ??= new HotkeyBinding();
                    s.AddMissingHotkeys();
                    return s;
                }
            }
            catch (Exception ex)
            {
                // Standardwerte, aber die alte Datei behalten: das nächste Speichern würde sie sonst überschreiben
                Log.Error("Einstellungen lesen", ex);
                try
                {
                    var keep = Path.Combine(Path.GetDirectoryName(path), $"settings.defekt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                    File.Copy(path, keep, overwrite: true);
                    BrokenFile = keep;
                }
                catch (Exception copy) { Log.Error("Einstellungen sichern", copy); }
            }
            return new AppSettings();
        }

        /// <summary>Neue Aktionen nach einem Update: Standard-Hotkey, außer der Nutzer hat ihn schon anders vergeben.</summary>
        internal void AddMissingHotkeys()
        {
            foreach (var (id, hotkey) in Actions.Defaults())
                if (!Hotkeys.ContainsKey(id))
                    Hotkeys[id] = Hotkeys.Values.Concat(Templates.Select(t => t.Hotkey)).Any(h => hotkey.SameAs(h)) ? new HotkeyBinding() : hotkey;
        }

        public void Save(string path = null)
        {
            path ??= FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Erst daneben schreiben, dann tauschen: ein Absturz mittendrin hinterlässt keine halbe Datei
            File.WriteAllText(path + ".neu", JsonSerializer.Serialize(this, Json));
            File.Move(path + ".neu", path, overwrite: true);
        }

        public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json);
    }
}
