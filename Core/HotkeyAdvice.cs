using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Glut.Core
{
    /// <summary>
    /// Was eine Kombination in anderen Programmen tut. Windows meldet nur Kollisionen mit anderen systemweiten Hotkeys;
    /// dass ein Browser Strg+Umschalt+T selbst braucht, erfährt man dort nicht. Solange Glut läuft, kommt die Taste im Browser nicht mehr an.
    /// </summary>
    /// <param name="Text">Wofür die Kombination sonst da ist.</param>
    /// <param name="Strong">true = stört fast überall oder im Browser, false = nur in einzelnen Programmen.</param>
    public record HotkeyConflict(string Text, bool Strong);

    public static class HotkeyAdvice
    {
        private const uint Ctrl = Native.MOD_CONTROL, Shift = Native.MOD_SHIFT, Alt = Native.MOD_ALT, Win = Native.MOD_WIN;

        // Quellen: Hilfeseiten von Chrome, Edge, Firefox, Google Docs und Google Tabellen (Stand Dezember 2026)
        private static readonly Dictionary<char, (string De, string En)> CtrlLetters = new()
        {
            ['A'] = ("Alles markieren", "Select all"), ['B'] = ("Fett", "Bold"), ['C'] = ("Kopieren", "Copy"),
            ['D'] = ("Lesezeichen", "Bookmark"), ['E'] = ("Suche", "Search"), ['F'] = ("Suchen", "Find"),
            ['G'] = ("Weitersuchen", "Find next"), ['H'] = ("Verlauf", "History"), ['I'] = ("Kursiv", "Italic"),
            ['J'] = ("Downloads", "Downloads"), ['K'] = ("Suche, Link einfügen", "Search, insert link"), ['L'] = ("Adressleiste", "Address bar"),
            ['M'] = ("Tab stummschalten", "Mute tab"), ['N'] = ("Neues Fenster", "New window"), ['O'] = ("Öffnen", "Open"),
            ['P'] = ("Drucken", "Print"), ['Q'] = ("Beenden", "Quit"), ['R'] = ("Neu laden", "Reload"),
            ['S'] = ("Speichern", "Save"), ['T'] = ("Neuer Tab", "New tab"), ['U'] = ("Unterstreichen, Quelltext", "Underline, page source"),
            ['V'] = ("Einfügen", "Paste"), ['W'] = ("Tab schließen", "Close tab"), ['X'] = ("Ausschneiden", "Cut"),
            ['Y'] = ("Wiederholen", "Redo"), ['Z'] = ("Rückgängig", "Undo"),
        };

        private static readonly Dictionary<char, (string De, string En)> CtrlShiftLetters = new()
        {
            ['A'] = ("Tabs durchsuchen", "Search tabs"), ['B'] = ("Lesezeichenleiste", "Bookmarks bar"), ['C'] = ("Entwicklertools, Kopieren im Terminal", "Developer tools, copy in terminals"),
            ['D'] = ("Alle Tabs als Lesezeichen", "Bookmark all tabs"), ['E'] = ("Suche, Netzwerkanalyse", "Search, network tools"), ['F'] = ("Add-ons, Suche in Dateien", "Add-ons, search in files"),
            ['G'] = ("Rückwärts suchen", "Find previous"), ['H'] = ("Verlauf", "History"), ['I'] = ("Entwicklertools", "Developer tools"),
            ['J'] = ("Entwicklertools", "Developer tools"), ['K'] = ("Tab duplizieren, Konsole", "Duplicate tab, console"), ['L'] = ("Einfügen und suchen", "Paste and search"),
            ['M'] = ("Profil wechseln", "Switch profile"), ['N'] = ("Privates Fenster", "Private window"), ['O'] = ("Lesezeichen verwalten", "Manage bookmarks"),
            ['P'] = ("Drucken, privates Fenster", "Print, private window"), ['R'] = ("Neu laden ohne Cache", "Reload without cache"), ['S'] = ("Browser-Screenshot, Speichern unter", "Browser screenshot, save as"),
            ['T'] = ("Geschlossenen Tab öffnen", "Reopen closed tab"), ['U'] = ("Laut vorlesen", "Read aloud"), ['V'] = ("Einfügen ohne Format", "Paste as plain text"),
            ['W'] = ("Fenster schließen", "Close window"), ['X'] = ("Schreibrichtung, Kontextmenü", "Text direction, context menu"), ['Y'] = ("Downloads, Sammlungen", "Downloads, collections"),
            ['Z'] = ("Wiederholen", "Redo"),
        };

        private static readonly (string De, string En)[] CtrlShiftDigits =
        {
            ("Google Tabellen: Spalten einblenden", "Google Sheets: show columns"),
            ("Google Tabellen: Zahlenformat", "Google Sheets: number format"),
            ("Google Tabellen: Uhrzeitformat", "Google Sheets: time format"),
            ("Google Tabellen: Datumsformat", "Google Sheets: date format"),
            ("Google Tabellen: Währungsformat", "Google Sheets: currency format"),
            ("Google Tabellen: Prozentformat", "Google Sheets: percent format"),
            ("Google Tabellen: Exponentialformat", "Google Sheets: exponent format"),
            ("Google Docs: nummerierte Liste", "Google Docs: numbered list"),
            ("Google Docs: Aufzählung", "Google Docs: bulleted list"),
            ("Google Docs: Checkliste", "Google Docs: checklist"),
        };

        /// <summary>Wobei die Kombination stört, oder null, wenn nichts bekannt ist.</summary>
        public static HotkeyConflict Find(HotkeyBinding b)
        {
            if (b == null || b.IsEmpty || (b.Modifiers & Win) != 0) return null; // Win-Kombinationen vergibt Windows selbst und meldet sie als belegt
            uint m = b.Modifiers & (Ctrl | Shift | Alt), k = b.Key;
            bool letter = k >= 0x41 && k <= 0x5A, digit = k >= 0x30 && k <= 0x39;
            HotkeyConflict Strong(string de, string en) => new(Lang.T(de, en), true);

            if (m == Shift && (letter || digit || k == 0x20 || k >= 0xBA && k <= 0xE2))
                return Strong("wird beim Schreiben gebraucht", "needed for typing");
            if (m == Shift && k is >= 0x21 and <= 0x28) return Strong("Text markieren", "Select text");
            if ((m & (Ctrl | Alt)) == (Ctrl | Alt) && AltGrCharacter(k, (m & Shift) != 0) is { } c)
                return Strong($"AltGr schreibt damit „{c}“", $"AltGr types “{c}” with it");
            if (letter && m == Ctrl) return Strong(CtrlLetters[(char)k].De, CtrlLetters[(char)k].En);
            if (letter && m == (Ctrl | Shift) && CtrlShiftLetters.TryGetValue((char)k, out var cs)) return Strong(cs.De, cs.En);
            if (digit && m == Ctrl) return k == 0x30 ? Strong("Zoom zurücksetzen", "Reset zoom") : Strong("Browser-Tab wechseln", "Switch browser tab");
            if (digit && m == Alt && k != 0x30) return Strong("Firefox: Tab wechseln", "Firefox: switch tab");
            if (letter && m == Alt) return Strong("öffnet Menüs", "opens menus");
            if (digit && m == (Ctrl | Shift)) return new(Lang.T(CtrlShiftDigits[k - 0x30].De, CtrlShiftDigits[k - 0x30].En), false);

            return (m, k) switch
            {
                (0, 0x70) => Strong("Hilfe", "Help"),
                (0, 0x71) => Strong("Umbenennen", "Rename"),
                (0, 0x72) or (Shift, 0x72) => Strong("Weitersuchen", "Find next"),
                (0, 0x74) or (Ctrl, 0x74) or (Shift, 0x74) => Strong("Neu laden", "Reload"),
                (0, 0x75) => Strong("Adressleiste", "Address bar"),
                (0, 0x7A) => Strong("Vollbild", "Full screen"),
                (0, 0x7B) => Strong("Entwicklertools", "Developer tools"),
                (Alt, 0x73) or (Ctrl, 0x73) => Strong("Fenster oder Tab schließen", "Close window or tab"),
                (Shift, 0x79) => Strong("Kontextmenü", "Context menu"),
                (Ctrl, 0x09) or (Ctrl | Shift, 0x09) or (Ctrl, 0x21) or (Ctrl, 0x22) => Strong("Tab wechseln", "Switch tab"),
                (Ctrl | Shift, 0x21) or (Ctrl | Shift, 0x22) => Strong("Tab verschieben", "Move tab"),
                (Ctrl | Shift, 0x2E) => Strong("Browserdaten löschen", "Delete browsing data"),
                (Ctrl, 0x2E) or (Ctrl, 0x08) => Strong("Wort löschen", "Delete word"),
                (Ctrl, >= 0x23 and <= 0x28) or (Ctrl | Shift, >= 0x23 and <= 0x28) => Strong("Cursor bewegen, Text markieren", "Move cursor, select text"),
                (Alt, 0x25) or (Alt, 0x27) => Strong("Zurück und Vorwärts", "Back and forward"),
                (Ctrl, 0x0D) or (Ctrl | Shift, 0x0D) or (Shift, 0x0D) => Strong("Absenden, Zeilenumbruch", "Submit, line break"),
                (Ctrl, 0xBB) or (Ctrl, 0xBD) or (Ctrl, 0x6B) or (Ctrl, 0x6D) => Strong("Zoom", "Zoom"),
                _ => null,
            };
        }

        /// <summary>Strg+Alt ist dasselbe wie AltGr: Auf deutschen Tastaturen steckt dahinter z. B. @, € oder {.</summary>
        private static string AltGrCharacter(uint vk, bool shift)
        {
            var state = new byte[256];
            state[0x11] = state[0x12] = 0x80;
            if (shift) state[0x10] = 0x80;
            var sb = new StringBuilder(8);
            // 4 = Tastaturzustand nicht verändern, sonst ginge ein gerade getippter Akzent verloren
            int n = Native.ToUnicodeEx(vk, Native.MapVirtualKey(vk, 0), state, sb, sb.Capacity, 4, Native.GetKeyboardLayout(0));
            return n != 0 && sb.Length > 0 && !char.IsControl(sb[0]) ? sb[0].ToString() : null;
        }

        /// <summary>
        /// Schlägt für störende Hotkeys einen Ersatz vor; alle anderen bleiben, wie sie sind.
        /// Zuerst die Standardtaste der Aktion, sonst die nächste freie Zifferntaste.
        /// </summary>
        /// <param name="current">Alle Hotkeys, auch die der Vorlagen („tpl:0“ …).</param>
        /// <param name="isFree">Prüft, ob Windows die Kombination noch vergeben kann.</param>
        public static Dictionary<string, HotkeyBinding> Replacements(IReadOnlyDictionary<string, HotkeyBinding> current, Func<HotkeyBinding, bool> isFree)
        {
            var result = new Dictionary<string, HotkeyBinding>();
            var defaults = Actions.Defaults();
            var clashing = current.Where(kv => Find(kv.Value)?.Strong == true).Select(kv => kv.Key).ToList();
            var taken = current.Where(kv => !clashing.Contains(kv.Key)).Select(kv => kv.Value).ToList();
            var digits = new[] { Ctrl | Shift, Ctrl | Shift | Alt }
                .SelectMany(m => Enumerable.Range(0x31, 9).Select(k => new HotkeyBinding(m, (uint)k))).ToList();

            bool Usable(HotkeyBinding b) => !b.IsEmpty && !taken.Any(b.SameAs) && Find(b)?.Strong != true && isFree(b);
            void Take(string id, HotkeyBinding b) { result[id] = b.Clone(); taken.Add(b); }

            // Erst alle Standardtasten vergeben, damit ein Ausweichplatz keiner anderen Aktion ihre Taste wegnimmt
            foreach (var id in clashing)
                if (defaults.TryGetValue(id, out var d) && Usable(d)) Take(id, d);
            foreach (var id in clashing.Where(id => !result.ContainsKey(id)))
                if (digits.FirstOrDefault(Usable) is { } free) Take(id, free);
            return result;
        }
    }
}
