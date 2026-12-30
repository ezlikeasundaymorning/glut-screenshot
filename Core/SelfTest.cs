using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Glut.Views;

namespace Glut.Core
{
    /// <summary>
    /// Automatischer Selbsttest ohne Nutzereingaben: „Glut.exe --selftest &lt;ordner&gt;“.
    /// Prüft Kernfunktionen und legt Bilder der Fenster als PNG ab.
    /// </summary>
    public static class SelfTest
    {
        /// <param name="part">„export“ = nur Herausschneiden, Dateien, Herausziehen und QR-Codes, „steps“ = nur der Schritt-Rekorder; null = alles.</param>
        public static async Task<int> Run(string outDir, string part = null)
        {
            Directory.CreateDirectory(outDir);
            Log.FolderOverride = outDir; // das echte Fehlerprotokoll bleibt unberührt
            File.Delete(Log.FilePath);
            var log = new StringBuilder();
            int fails = 0;
            void Skip(string name, string why) => log.AppendLine($"SKIP  {name}  –  {why}");
            Lang.Set(Lang.De); // Vergleichstexte sind deutsch, Englisch wird in Abschnitt 9 geprüft
            void Check(string name, bool ok, string detail = "")
            {
                log.AppendLine($"{(ok ? "OK  " : "FAIL")}  {name}{(detail.Length > 0 ? "  –  " + detail : "")}");
                if (!ok) fails++;
                File.WriteAllText(Path.Combine(outDir, "bericht.txt"), log.ToString(), Encoding.UTF8); // bei einem Abbruch sieht man, wie weit er kam
            }

            if (part is "export" or "steps")
            {
                try
                {
                    if (part == "steps") await TestSteps(outDir, RenderSample(), Ocr.IsAvailable, (name, ok, detail) => Check(name, ok, detail), Skip);
                    else await TestExport(outDir, RenderSample(), Ocr.IsAvailable, (name, ok, detail) => Check(name, ok, detail));
                }
                catch (Exception ex) { Check("Ausnahme", false, ex.ToString()); }
                log.AppendLine($"== {fails} Fehler ==");
                File.WriteAllText(Path.Combine(outDir, "bericht.txt"), log.ToString(), Encoding.UTF8);
                return fails;
            }

            try
            {
                // 1) Einstellungen
                var s = new AppSettings();
                var clone = s.Clone();
                Check("Einstellungen: Standard-Hotkeys", clone.Hotkeys[Actions.Region].ToString() == "Strg+Umschalt+1", clone.Hotkeys[Actions.Region].ToString());
                Check("Einstellungen: Vorlagen", clone.Templates.Count == 4);
                Check("Einstellungen: Verlauf ist für Claude zunächst gesperrt", !clone.AllowMcpHistory);
                var defs = Actions.Defaults().Where(d => d.Key is not (Actions.Clipboard or Actions.Steps)).Select(d => d.Value).ToList(); // diese beiden haben ab Werk keinen Hotkey
                Check("Einstellungen: Standard-Hotkeys ohne Buchstaben und ohne Doppelte",
                    defs.All(h => h.Key >= 0x31 && h.Key <= 0x39) && defs.Select(h => h.ToString()).Distinct().Count() == defs.Count,
                    string.Join(", ", defs));

                // 2) Hotkeys
                using (var hm = new HotkeyManager())
                {
                    var test = new HotkeyBinding(Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, 0x7B); // Strg+Alt+Umschalt+F12
                    Check("Hotkey: freie Kombination erkannt", hm.IsFree(test));
                    Check("Hotkey: registrieren", hm.Register("x", test));
                    Check("Hotkey: eigene Belegung wird als belegt erkannt", !hm.IsFree(test));
                    hm.UnregisterAll();
                    Check("Hotkey: nach Abmelden wieder frei", hm.IsFree(test));
                    Check("Hotkey: Anzeige", test.ToString() == "Strg+Umschalt+Alt+F12", test.ToString());
                }

                // 2b) Hotkeys: was sie in anderen Programmen stören
                HotkeyBinding Hk(uint m, char k) => new(m, k);
                const uint cs = Native.MOD_CONTROL | Native.MOD_SHIFT;
                Check("Hotkey-Kollision: Browser- und Schreibtasten erkannt",
                    new[] { Hk(Native.MOD_CONTROL, 'A'), Hk(cs, 'C'), Hk(cs, 'T'), Hk(cs, 'D'), Hk(Native.MOD_CONTROL, '1'), Hk(Native.MOD_SHIFT, 'A'), new(0, 0x74) }.All(h => HotkeyAdvice.Find(h)?.Strong == true),
                    HotkeyAdvice.Find(Hk(cs, 'T'))?.Text);
                Check("Hotkey-Kollision: Standardtasten stören keinen Browser", defs.All(h => HotkeyAdvice.Find(h) is { Strong: false }), HotkeyAdvice.Find(Hk(cs, '5'))?.Text);
                Check("Hotkey-Kollision: Druck und Strg+Alt+Umschalt+F12 frei", HotkeyAdvice.Find(new(0, 0x2C)) == null && HotkeyAdvice.Find(new(cs | Native.MOD_ALT, 0x7B)) == null);
                if ((Native.GetKeyboardLayout(0).ToInt64() & 0xFFFF) == 0x0407)
                    Check("Hotkey-Kollision: AltGr-Zeichen erkannt", HotkeyAdvice.Find(Hk(Native.MOD_CONTROL | Native.MOD_ALT, 'Q'))?.Text.Contains('@') == true, HotkeyAdvice.Find(Hk(Native.MOD_CONTROL | Native.MOD_ALT, 'Q'))?.Text);

                // Stand aus Version 0.1: die vier störenden werden ersetzt, der Rest bleibt
                var oldKeys = Actions.Defaults();
                oldKeys[Actions.Region] = Hk(Native.MOD_CONTROL, 'A');
                oldKeys[Actions.Claude] = Hk(cs, 'C');
                oldKeys[Actions.Ocr] = Hk(cs, 'T');
                oldKeys[Actions.Delayed] = Hk(cs, 'D');
                var swap = HotkeyAdvice.Replacements(oldKeys, _ => true);
                Check("Hotkey ersetzen: alte Tasten werden zu Standardtasten", swap.Count == 4 && swap.All(kv => kv.Value.SameAs(Actions.Defaults()[kv.Key])), string.Join(", ", swap.Select(kv => $"{kv.Key}={kv.Value}")));
                oldKeys[Actions.Window] = Hk(cs, '5');
                oldKeys["tpl:0"] = Hk(cs, 'N');
                swap = HotkeyAdvice.Replacements(oldKeys, h => !h.SameAs(Hk(cs, '1')));
                var after = oldKeys.ToDictionary(kv => kv.Key, kv => swap.GetValueOrDefault(kv.Key, kv.Value)).Values.Where(h => !h.IsEmpty).ToList();
                Check("Hotkey ersetzen: nichts doppelt, nichts Belegtes, nichts Störendes",
                    swap.Count == 5 && !swap.ContainsKey(Actions.Window) && after.Select(h => h.ToString()).Distinct().Count() == after.Count
                    && after.All(h => HotkeyAdvice.Find(h)?.Strong != true && !h.SameAs(Hk(cs, '1'))), string.Join(", ", swap.Select(kv => $"{kv.Key}={kv.Value}")));

                // 2c) Der Tastendruck kommt bei der richtigen Aktion an (Nachricht von Windows nachgestellt, keine echten Tasten)
                using (var hm = new HotkeyManager())
                {
                    string got = null;
                    hm.Pressed += a => got = a;
                    var key = new HotkeyBinding(cs | Native.MOD_ALT, 0x7A);
                    bool registered = hm.Register(Actions.Ocr, key);
                    hm.SimulatePress(Actions.Ocr);
                    Check("Hotkey: Tastendruck startet die Texterkennung", registered && got == Actions.Ocr, got ?? "nichts");
                }

                // 3) Bildschirmaufnahme
                var shot = ScreenCapture.CaptureVirtualScreen();
                Check("Aufnahme: virtueller Bildschirm", shot.Image.PixelWidth > 0 && shot.Image.PixelHeight > 0,
                    $"{shot.Image.PixelWidth}×{shot.Image.PixelHeight} @ {shot.Left},{shot.Top}");
                var crop = Img.Crop(shot.Image, new Int32Rect(10, 10, 200, 100));
                Check("Bild: zuschneiden", crop.PixelWidth == 200 && crop.PixelHeight == 100);
                var pix = Img.Pixelate(shot.Image, new Int32Rect(0, 0, 120, 60), 12);
                Check("Bild: verpixeln", pix != null && pix.PixelWidth == 120);
                Check("Bild: PNG kodieren", Img.Encode(crop, "png").Length > 100);
                Check("Bild: JPG kodieren", Img.Encode(crop, "jpg").Length > 100);

                // 3b) Fensteraufnahme
                var taskbar = Native.FindWindow("Shell_TrayWnd", null);
                Check("Fenster: Taskleiste wird nicht aufgenommen", !WindowCapture.IsCapturable(taskbar));
                Check("Fenster: Desktop wird nicht aufgenommen", !WindowCapture.IsCapturable(Native.FindWindow("Progman", null)));
                Check("Fenster: kein Fenster → nichts", !WindowCapture.IsCapturable(IntPtr.Zero));
                var foreign = System.Diagnostics.Process.GetProcesses()
                    .Select(p => { try { return p.MainWindowHandle; } catch { return IntPtr.Zero; } })
                    .FirstOrDefault(h => h != IntPtr.Zero && WindowCapture.IsCapturable(h));
                if (foreign != IntPtr.Zero)
                {
                    var b = ScreenCapture.WindowBounds(foreign).Value;
                    var wimg = WindowCapture.Capture(foreign);
                    int maxW = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), maxH = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
                    Check("Fenster: Aufnahme ohne Schattenrand, im Bildschirm",
                        wimg != null && wimg.PixelWidth <= b.Width && wimg.PixelHeight <= b.Height && wimg.PixelWidth <= maxW && wimg.PixelHeight <= maxH,
                        $"{wimg?.PixelWidth}×{wimg?.PixelHeight}, sichtbarer Rahmen {b.Width}×{b.Height}");
                    if (wimg != null) Save(wimg, Path.Combine(outDir, "fenster.png"));
                }
                using (var wc = new WindowCapture())
                    Check("Fenster: Ziel ist nie Glut selbst oder die Taskleiste", wc.Target() == IntPtr.Zero || WindowCapture.IsCapturable(wc.Target()));

                // 3c) Ziel-KI
                var ai = new AppSettings();
                Check("KI: Standard ist Claude", AiTargets.Resolve(ai).Name == "Claude");
                ai.AiTargetId = "chatgpt";
                Check("KI: ChatGPT auswählbar", AiTargets.Resolve(ai).Url.StartsWith("https://chatgpt.com"));
                ai.AiTargetId = AiTargets.CustomId; ai.CustomAiName = "Test-KI"; ai.CustomAiProcess = "testki.exe, andere"; ai.CustomAiTitle = "Test";
                var custom = AiTargets.Resolve(ai);
                Check("KI: eigenes Ziel", custom.Name == "Test-KI" && custom.Processes.SequenceEqual(new[] { "testki", "andere" }) && custom.Titles[0] == "Test",
                    string.Join("|", custom.Processes));
                ai.CustomAiName = "";
                Check("KI: eigenes Ziel ohne Namen → Claude", AiTargets.Resolve(ai).Id == "claude");
                Check("KI: alle Ziele haben Name und Web-Adresse", AiTargets.Known.All(t => t.Name != "" && t.Url.StartsWith("https://")),
                    $"{AiTargets.Known.Length} Ziele");
                AiTarget Ai(string id) => AiTargets.Known.First(t => t.Id == id);
                Check("KI im Browser: Adresse entscheidet",
                    BrowserTabs.Shows(Ai("claude"), "Neuer Chat - Google Chrome", "claude.ai/new") && BrowserTabs.Shows(Ai("chatgpt"), "Rezepte - Google Chrome", "https://chatgpt.com/c/1")
                    && BrowserTabs.Shows(Ai("perplexity"), "x", "www.perplexity.ai") && BrowserTabs.Shows(Ai("grok"), "x", "x.com/i/grok?a=1"));
                Check("KI im Browser: Artikel und fremde Seiten zählen nicht",
                    !BrowserTabs.Shows(Ai("claude"), "Claude - Wikipedia - Google Chrome", "de.wikipedia.org/wiki/Claude") && !BrowserTabs.Shows(Ai("claude"), "Claude", "claude.ai.example.com")
                    && !BrowserTabs.Shows(Ai("claude"), "Claude", "https://claude.ai@example.com/") && !BrowserTabs.Shows(Ai("claude"), "Claude", "notclaude.ai") && !BrowserTabs.Shows(Ai("grok"), "Grok", "x.com/home"));
                Check("KI im Browser: ohne lesbare Adresse zählt ein eigener Titelteil",
                    BrowserTabs.Shows(Ai("claude"), "Neuer Chat - Claude - Google Chrome", null) && BrowserTabs.Shows(Ai("claude"), "Claude und 3 weitere Seiten - Persönlich – Microsoft Edge", null)
                    && !BrowserTabs.Shows(Ai("claude"), "Claude 5 im großen Test - Magazin - Google Chrome", null) && !BrowserTabs.Shows(Ai("poe"), "Edgar Allan Poe – Gedichte - Mozilla Firefox", null));
                Check("KI im Browser: eigenes Ziel nach Stichwort", BrowserTabs.Shows(custom, "Mein Test-Chat", "localhost:3000/chat"));
                Check("KI: alle Ziele haben eine passende Adresse", AiTargets.Known.All(t => BrowserTabs.Shows(t, "", t.Url)));
                var tabs = ClaudeSender.BrowserWindows().Select(h =>
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    bool readable = BrowserTabs.ParseAddress(BrowserTabs.ReadAddress(h)) != null;
                    return $"{(readable ? "lesbar" : "nicht lesbar")} in {clock.ElapsedMilliseconds} ms"; // die Adresse selbst gehört nicht in den Bericht
                }).ToList();
                Check("KI im Browser: Adresszeile offener Browserfenster", true, tabs.Count == 0 ? "kein Browser offen" : string.Join(", ", tabs));
                var foundAi = AiTargets.Known.Where(t => ClaudeSender.FindWindow(t) != IntPtr.Zero).Select(t => t.Name).ToList();
                Check("KI: Fenstersuche läuft für alle Ziele", true, "offen: " + (foundAi.Count == 0 ? "keine" : string.Join(", ", foundAi)));

                // 4) Texterkennung + sensible Daten auf einem erzeugten Testbild
                var sample = RenderSample();
                Save(sample, Path.Combine(outDir, "testbild.png"));
                bool ocr = Ocr.IsAvailable;
                var hits = new List<SensitiveHit>();
                if (!ocr)
                {
                    // Z. B. auf Build-Servern ohne Sprachpaket: Editor und Schwärzen trotzdem mit einer festen Stelle prüfen
                    Skip("OCR und sensible Daten", "auf diesem Rechner ist keine Windows-Texterkennung installiert");
                    hits.Add(new SensitiveHit("E-Mail", "max.mustermann@example.com", new Rect(135, 30, 330, 34)));
                }
                else
                {
                var lines = await Ocr.RecognizeAsync(sample);
                var text = Ocr.ToText(lines);
                log.AppendLine("----- erkannter Text -----").AppendLine(text).AppendLine("--------------------------");
                Check("OCR: Text erkannt", text.Contains("Kontakt") || text.Contains("Text"));
                hits = Ocr.FindSensitive(lines);
                var kinds = string.Join(", ", hits.Select(h => $"{h.Kind}={h.Value}"));
                Check("Sensibel: E-Mail", hits.Any(h => h.Kind == "E-Mail"), kinds);
                Check("Sensibel: IBAN", hits.Any(h => h.Kind == "IBAN"));
                Check("Sensibel: Telefon", hits.Any(h => h.Kind == "Telefon"));
                Check("Sensibel: API-Schlüssel", hits.Any(h => h.Kind == "API-Schlüssel"));
                Check("Sensibel: normaler Text bleibt unmarkiert", !hits.Any(h => h.Value.Contains("Normaler")));
                }

                // 4a) Zugangsdaten und eigene Begriffe an festen Zeilen: unabhängig davon, wie gut die Texterkennung liest
                OcrLine Line(string t, double x = 10, double y = 10)
                {
                    var words = new List<OcrWord>();
                    double at = x;
                    foreach (var w in t.Split(' ')) { words.Add(new OcrWord(w, new Rect(at, y, w.Length * 10, 20))); at += w.Length * 10 + 10; }
                    return new OcrLine(t, words);
                }
                string Found(string t, params string[] own) => string.Join("|", Ocr.FindSensitive(new List<OcrLine> { Line(t) }, own).Select(h => h.Value));
                void Finds(string t, string expected, params string[] own) { var got = Found(t, own); Check($"Sensibel: „{t}“", got == expected, got == "" ? "nichts" : got); }
                Finds("Passwort: Geheim42!", "Geheim42!");
                Finds("WLAN-Passwort (Gast): blau Wal 77", "blau Wal 77");
                Finds("Password: hunter2x Benutzer: max", "hunter2x");
                Finds("\"password\": \"abc123\",", "abc123\",");
                Finds("DB_PASSWORD=s3cr3t", "s3cr3t");
                Finds("Passwort: Geh@im.de42", "Geh@im.de|Geh@im.de42");
                Finds("PIN: 4711", "4711");
                Finds("https://max:geheim1@example.org/x", "geheim1@example.org");
                Finds("postgres://max:geheim1@localhost/db", "geheim1");
                Finds("Passwort vergessen? Hier klicken", "");
                Finds("password: string", "");
                Finds("Passwort: ••••••••", "");
                Finds("Passwort: Benutzer:", "");
                Finds("max_tokens: 4096", "");
                Finds("Spinnen: 12345", "");
                Finds("Rechnung an MUSTER  GmbH".Replace("  ", " "), "MUSTER GmbH", "Muster GmbH");
                Finds("Projekt Seeadler-2", "Seeadler", "seeadler");
                Finds("Maximal Max", "Max", "max");
                Finds("Formel a+b (x)", "a+b (x)", "a+b (x)");
                var form = Ocr.FindSensitive(new List<OcrLine> { Line("Kennwort:"), Line("Tr0ub4dor", 150, 12), Line("Hinweis", 150, 60) }, Array.Empty<string>());
                Check("Sensibel: Wert rechts neben der Beschriftung", form.Count == 1 && form[0].Value == "Tr0ub4dor" && form[0].Box.Contains(new Rect(150, 12, 90, 20)));
                var label = Ocr.FindSensitive(new List<OcrLine> { Line("Passwort: Geheim42!") }, Array.Empty<string>())[0].Box;
                Check("Sensibel: nur der Wert wird geschwärzt, nicht die Beschriftung", label.Left > 100 && label.Right >= 200, $"{label}");
                var pem = Ocr.FindSensitive(new List<OcrLine> { Line("-----BEGIN RSA PRIVATE KEY-----"), Line("MIIEpAIBAAKCAQEA7bq+x/9", 10, 40), Line("Qw==", 10, 70), Line("-----END RSA PRIVATE KEY-----", 10, 100), Line("Danach", 10, 130) }, Array.Empty<string>());
                Check("Sensibel: privater Schlüssel über mehrere Zeilen", pem.Count == 4 && pem.All(h => h.Kind == Ocr.PrivateKey), $"{pem.Count} Zeilen");
                Check("Eigene Begriffe: Eingabe wird bereinigt", SettingsWindow.ParseTerms(" Muster GmbH \r\n\r\nmuster gmbh\nSeeadler").SequenceEqual(new[] { "Muster GmbH", "Seeadler" }));
                Check("Sprache: neue Fundarten benannt", Lang.Kind(Ocr.Credentials) != "" && Lang.Kind(Ocr.CustomTerm) == Lang.T("eigener Begriff", "custom term"));

                // 4a1) Sensible Stellen in reinem Text
                string Clean(string t, IEnumerable<SensitiveHit> known = null, params string[] own) => TextCheck.Replace(t, TextCheck.Find(t, known, own));
                void Cleans(string t, string expected) { var got = Clean(t); Check($"Text ersetzen: „{t.Replace("\r\n", " | ")}“", got == expected, got.Replace("\r\n", " | ")); }
                Cleans("Mail  an max@example.com, bitte\r\nPasswort:   blau Wal 77\r\nEnde", "Mail  an [E-Mail] bitte\r\nPasswort:   [Zugangsdaten]\r\nEnde");
                Cleans("Zeile eins\n\n\tIBAN DE89 3704 0044 0532 0130 00 ok", "Zeile eins\n\n\tIBAN [IBAN] ok");
                Cleans("Ganz normaler Text", "Ganz normaler Text");
                Cleans("", "");
                Check("Text ersetzen: eigener Begriff", Clean("Angebot für Muster GmbH heute", null, "Muster GmbH") == "Angebot für [eigener Begriff] heute", Clean("Angebot für Muster GmbH heute", null, "Muster GmbH"));
                Check("Text ersetzen: Fund aus dem Bild gilt auch ohne Beschriftung daneben", Clean("Kennwort:\r\nHinweis\r\nTr0ub4dor", form) == "Kennwort:\r\nHinweis\r\n[Zugangsdaten]", Clean("Kennwort:\r\nHinweis\r\nTr0ub4dor", form));
                Check("Text ersetzen: Platzhalter sind kein neuer Fund", TextCheck.Find("Passwort: [Zugangsdaten]\r\nan [eigener Begriff], [E-Mail]", null, new[] { "Begriff", "Mail" }).Count == 0);
                Check("Text: Zeilen verbinden", TextCheck.JoinLines("Der Bild-\r\nschirm ist\r\nneu.\r\n\r\nZweiter Absatz\r\nEin- \r\nund Ausgang") == "Der Bildschirm ist neu.\r\n\r\nZweiter Absatz Ein- und Ausgang", TextCheck.JoinLines("Der Bild-\r\nschirm ist\r\nneu.\r\n\r\nZweiter Absatz\r\nEin- \r\nund Ausgang").Replace("\r\n", " | "));
                Check("Text: Begleittext davor", TextCheck.WithPrompt("Erkläre:", "abc") == "Erkläre:\r\n\r\nabc" && TextCheck.WithPrompt(null, "abc") == "abc");
                var checkWas = App.Instance.Settings.CheckSensitiveBeforeSend;
                App.Instance.Settings.CheckSensitiveBeforeSend = true;
                const string sampleText = "Kontakt: max.mustermann@example.com\r\nPasswort: Geheim42!\r\nNormaler Text\r\nohne Daten";
                var textWin = new TextWindow(sampleText, new List<SensitiveHit>()) { ShowActivated = false };
                textWin.Show();
                Check("Textfenster: Funde halten das Senden an", !textWin.CheckBeforeSend(-1) && textWin.IsWaiting);
                await Task.Delay(300);
                SaveWindow(textWin, Path.Combine(outDir, "text_pruefung.png"));
                Check("Textfenster: Ersetzen räumt alles weg, danach ist Senden frei", textWin.ReplaceSensitive() == 2 && !textWin.IsWaiting && textWin.CheckBeforeSend(-1)
                    && textWin.Text == "Kontakt: [E-Mail]\r\nPasswort: [Zugangsdaten]\r\nNormaler Text\r\nohne Daten", textWin.Text.Replace("\r\n", " | "));
                textWin.Box.Undo();
                Check("Textfenster: Ersetzen lässt sich rückgängig machen", textWin.Text == sampleText, textWin.Text.Replace("\r\n", " | "));
                textWin.Box.Undo();
                Check("Textfenster: Anfangstext bleibt beim Rückgängigmachen", textWin.Text == sampleText);
                textWin.Box.Select(sampleText.IndexOf("Normaler"), sampleText.Length - sampleText.IndexOf("Normaler"));
                textWin.JoinLines();
                Check("Textfenster: nur die Auswahl wird verbunden", textWin.Text == "Kontakt: max.mustermann@example.com\r\nPasswort: Geheim42!\r\nNormaler Text ohne Daten", textWin.Text.Replace("\r\n", " | "));
                App.Instance.Settings.CheckSensitiveBeforeSend = false;
                Check("Textfenster: ausgeschaltete Prüfung hält nichts auf", textWin.CheckBeforeSend(-1));
                App.Instance.Settings.CheckSensitiveBeforeSend = checkWas;
                textWin.Close();

                // 4a1b) Tabellen
                string Md(params OcrLine[] ls) => OcrTable.Find(ls.ToList())?.ToMarkdown();
                string Flatly(string t) => t?.Replace("\r\n", " / ") ?? "null";
                // so liest Windows Tabellen oft: Spalte für Spalte
                var byColumn = new[] { Line("Preisliste 2027", 10, 0), Line("Artikel", 10, 40), Line("Roter Apfel", 10, 80), Line("Birne", 10, 120), Line("Menge", 200, 41), Line("3", 230, 80), Line("12", 220, 121), Line("Preis", 330, 40), Line("1,20 €", 330, 80), Line("0,90 €", 330, 120), Line("Alle Preise netto", 10, 170) };
                const string prices = "Preisliste 2027\r\n\r\n| Artikel | Menge | Preis |\r\n| --- | --- | --- |\r\n| Roter Apfel | 3 | 1,20 € |\r\n| Birne | 12 | 0,90 € |\r\n\r\nAlle Preise netto";
                Check("Tabelle: Spalten wieder zu Zeilen, Text davor und danach", Md(byColumn) == prices, Flatly(Md(byColumn)));
                Check("Tabelle: leere Zelle bleibt leer", Md(Line("A", 10, 0), Line("B", 100, 0), Line("C", 200, 0), Line("a1", 10, 40), Line("c1", 200, 40)) == "| A | B | C |\r\n| --- | --- | --- |\r\n| a1 |  | c1 |");
                Check("Tabelle: Überschrift über mehreren Spalten verschmilzt sie nicht",
                    Md(Line("Name", 10, 0), Line("Adresse und Wohnort heute", 150, 0), Line("Max", 10, 40), Line("Weg 1", 150, 40), Line("Bonn", 300, 40), Line("Eva", 10, 80), Line("Weg 2", 150, 80), Line("Köln", 300, 80), Line("Ute", 10, 120), Line("Weg 3", 150, 120), Line("Kiel", 300, 120))
                    ?.EndsWith("| Ute | Weg 3 | Kiel |") == true);
                Check("Tabelle: umbrochene Zellen gehören zu ihrer Zeile", Md(Line("Land", 10, 0), Line("Haupt-", 200, -12), Line("stadt", 200, 12), Line("Seit", 330, 0),
                    Line("Baden-", 10, 48), Line("Württemberg", 10, 72), Line("Stuttgart", 200, 60), Line("1952", 330, 60), Line("Bayern", 10, 120), Line("München", 200, 120), Line("1949", 330, 120),
                    Line("Sachsen-", 10, 168), Line("Anhalt", 10, 192), Line("Magdeburg", 200, 180), Line("1990", 330, 180))
                    == "| Land | Hauptstadt | Seit |\r\n| --- | --- | --- |\r\n| Baden-Württemberg | Stuttgart | 1952 |\r\n| Bayern | München | 1949 |\r\n| Sachsen-Anhalt | Magdeburg | 1990 |");
                Check("Tabelle: Zeile mit nur einer Zelle bleibt eine eigene Zeile", Md(Line("A", 10, 0), Line("B", 100, 0), Line("C", 200, 0), Line("a1", 10, 40), Line("b1", 100, 40), Line("c1", 200, 40),
                    Line("Summe", 10, 80), Line("a3", 10, 120), Line("b3", 100, 120), Line("c3", 200, 120), Line("a4", 10, 160), Line("b4", 100, 160), Line("c4", 200, 160))?.Contains("| Summe |  |  |") == true);
                Check("Tabelle: Fließtext ist keine", Md(Line("Das ist ein Satz", 10, 0), Line("und noch einer", 10, 40), Line("Ende", 10, 80)) == null && Md() == null && Md(Line("Allein")) == null);
                Check("Tabelle: Menü oben und Status unten machen aus Text keine", Md(Line("Datei", 10, 0), Line("Hilfe", 200, 0), Line("Erste Zeile", 10, 40), Line("Zweite Zeile", 10, 80), Line("Dritte Zeile", 10, 120), Line("Zeile 1", 10, 160), Line("UTF-8", 200, 160)) == null);
                Check("Tabelle für Excel: nur die Tabelle, mit Tabulatoren", OcrTable.ToTabs(prices) == "Artikel\tMenge\tPreis\r\nRoter Apfel\t3\t1,20 €\r\nBirne\t12\t0,90 €" && OcrTable.ToTabs("a | b\r\nkeine Tabelle") == null, Flatly(OcrTable.ToTabs(prices)));
                Check("Tabelle für Excel: Formeln laufen nicht, Zahlen bleiben Zahlen", OcrTable.ToTabs("| a | b | c | d | e |\r\n| --- | --- | --- | --- | --- |\r\n| =1+1 | -5,20 € | @x | 5\" | -cmd |") == "a\tb\tc\td\te\r\n'=1+1\t-5,20 €\t'@x\t\"5\"\"\"\t'-cmd", Flatly(OcrTable.ToTabs("| a | b |\r\n| --- | --- |\r\n| =1+1 | -5,20 € |")));
                var pipe = Md(Line("a|b", 10, 0), Line("x", 200, 0), Line("c", 10, 40), Line("y", 200, 40));
                var htmlMd = "| Name | Telefon | Datum | Wert |\r\n| --- | --- | --- | --- |\r\n| Müller <b> & Co | 07231 55 | 1-5 | 12,5 |\r\n| =1+1 | +49 7231 | x | -3 |";
                var html = OcrTable.ToHtml(htmlMd);
                Check("Excel-Format: Telefonnummern, 1-5 und Formeln bleiben Text, Zahlen nicht", new[] { "07231 55", "1-5", "=1+1", "+49 7231" }.All(v => html.Contains("mso-number-format:\"\\@\"'>" + v + "<")) && new[] { "12,5", "-3" }.All(v => html.Contains("white-space:normal'>" + v + "<")), html);
                Check("Excel-Format: Sonderzeichen sind entschärft", html.Contains("M&#252;ller &lt;b&gt; &amp; Co") || html.Contains("Müller &lt;b&gt; &amp; Co"), html);
                var clip = OcrTable.ClipboardHtml("<table>ü€</table>");
                var clipBytes = System.Text.Encoding.UTF8.GetBytes(clip);
                int Offset(string key) => int.Parse(clip.Substring(clip.IndexOf(key) + key.Length, 10));
                Check("Excel-Format: Positionen für die Zwischenablage stimmen", System.Text.Encoding.UTF8.GetString(clipBytes[Offset("StartFragment:")..Offset("EndFragment:")]) == "<table>ü€</table>" && Offset("EndHTML:") == clipBytes.Length && System.Text.Encoding.UTF8.GetString(clipBytes[Offset("StartHTML:")..]).StartsWith("<html"));
                Check("Tabelle: Trennstrich in einer Zelle", OcrTable.ToTabs(pipe) == "a|b\tx\r\nc\ty", Flatly(pipe));

                var login = RecognizedText.From(new List<OcrLine> { Line("Dienst Passwort:", 10, 0), Line("blau Wal", 260, 0), Line("Ort Mail", 10, 40), Line("max@example.com", 260, 40), Line("Normal", 10, 80), Line("bleibt", 260, 80) });
                var safe = login.Table == null ? null : Clean(login.Table, login.Known);
                Check("Tabelle: sensible Daten verschwinden, die Tabelle bleibt", safe != null && !safe.Contains("Wal") && !safe.Contains("example") && safe.Contains("| Normal | bleibt |") && safe.Split("\r\n").All(l => l.StartsWith("| ") && l.EndsWith(" |")) && OcrTable.ToTabs(safe).Split("\r\n").All(l => l.Count(c => c == '\t') == 1), Flatly(safe));
                // Ein Fund, der im Bild über zwei Spalten reicht
                var wide = RecognizedText.From(new List<OcrLine> { new("Passwort: blau Wal77", new List<OcrWord> { new("Passwort:", new Rect(10, 0, 90, 20)), new("blau", new Rect(200, 0, 40, 20)), new("Wal77", new Rect(400, 0, 50, 20)) }), Line("a", 10, 40), Line("b", 200, 40), Line("c", 400, 40) });
                var wideSafe = Clean(wide.Table ?? "", wide.Known);
                Check("Tabelle: Fund über zwei Zellen wird in beiden ersetzt", wideSafe == "| Passwort: | [Zugangsdaten] | [Zugangsdaten] |\r\n| --- | --- | --- |\r\n| a | b | c |", Flatly(wideSafe));

                var tableWin = new TextWindow(login.Text, login.Known, login.Table) { ShowActivated = false };
                tableWin.Show();
                tableWin.ReplaceSensitive();
                tableWin.ShowTable();
                Check("Textfenster: Tabelle bringt ersetzte Daten nicht zurück", tableWin.Text == safe && !tableWin.TableForExcel().Contains("Wal"), Flatly(tableWin.Text));
                tableWin.Close();
                var plainWin = new TextWindow(Ocr.ToText(byColumn.ToList()), new List<SensitiveHit>(), prices) { ShowActivated = false };
                plainWin.Show();
                await Task.Delay(300);
                SaveWindow(plainWin, Path.Combine(outDir, "text_tabelle_vorher.png"));
                Check("Textfenster: für Excel zeigt erst die Tabelle", plainWin.TableForExcel()?.StartsWith("Artikel\tMenge") == true && plainWin.Text == prices && !plainWin.BtnTable.IsVisible && plainWin.BtnExcel.IsVisible);
                await Task.Delay(200);
                SaveWindow(plainWin, Path.Combine(outDir, "text_tabelle.png"));
                plainWin.Box.Undo();
                Check("Textfenster: Rückgängig zeigt wieder den Text", plainWin.Text.StartsWith("Preisliste 2027\r\nArtikel") && plainWin.BtnTable.IsVisible);
                plainWin.Close();

                // 4a1b) Tabellen aus mehreren Bildern verbinden
                List<TableRow> Table(params string[] rows) => rows.Select(r => new TableRow(r.Split('|'), null, new Rect[r.Split('|').Length])).ToList();
                string Joined(params List<TableRow>[] parts) => TableMerge.Join(parts) is { } j ? string.Join(" / ", j.Rows.Select(r => r.Cells[0])) + " -" + j.Dropped : null;
                var part1 = Table("Name|Ort|Nr", "Anna|Ulm|1", "Ben|Ulm|2", "Cem|Bonn|3", "Dora|Kiel|4");
                Check("Tabellen verbinden: Kopfzeile und Überschneidung nur einmal", Joined(part1, Table("Name|Ort|Nr", "Cem|Bonn|3", "Dora|Kiel|4", "Emil|Ulm|5")) == "Name / Anna / Ben / Cem / Dora / Emil -3", Joined(part1, Table("Name|Ort|Nr", "Cem|Bonn|3", "Dora|Kiel|4", "Emil|Ulm|5")));
                Check("Tabellen verbinden: ohne Überschneidung bleibt alles", Joined(part1, Table("Emil|Ulm|5", "Fee|Ulm|6")) == "Name / Anna / Ben / Cem / Dora / Emil / Fee -0");
                Check("Tabellen verbinden: ähnliche Einträge sind keine doppelten", Joined(Table("Name|Ort|Art", "Anna|Ulm|Maler", "Ben|Ulm|Maler"), Table("Cem|Ulm|Maler", "Dora|Ulm|Maler")) == "Name / Anna / Ben / Cem / Dora -0");
                Check("Tabellen verbinden: halb abgeschnittene Zeile wird durch die ganze ersetzt", Joined(Table("Name|Ort|Nr", "Anna|Ulm|1", "Ben|Ulm|2", "Cem|Bonn|3", "D0r~||"), Table("Ben|Ulm|2", "Cem|Bonn|3", "Dora|Kiel|4")) == "Name / Anna / Ben / Cem / Dora -3"
                    && Joined(part1, Table("B~|Ul|", "Cem|Bonn|3", "Dora|Kiel|4", "Emil|Ulm|5")) == "Name / Anna / Ben / Cem / Dora / Emil -3", Joined(part1, Table("B~|Ul|", "Cem|Bonn|3", "Dora|Kiel|4", "Emil|Ulm|5")));
                Check("Tabellen verbinden: andere Spaltenzahl wird nicht vermischt", Joined(part1, Table("a|b", "c|d")) == null && TableMerge.Join(new List<TableRow>[] { part1, null }) == null);

                // 4a1c) Zellenansicht
                var cellText = "Oben\r\n\r\n| Name | Ort | Nr |\r\n| --- | --- | --- |\r\n| Anna | Ulm | 1 |\r\n| a\\|b |  | 2 |\r\n\r\nUnten";
                var cellWin = new TextWindow(cellText, new List<SensitiveHit>(), cellText) { ShowActivated = false };
                cellWin.Show();
                cellWin.ShowGrid(true);
                await Task.Delay(200);
                Check("Zellen: Tabelle steht in Zellen", cellWin.IsGrid && cellWin.Rows.Count == 3 && cellWin.Rows[2].Cells.SequenceEqual(new[] { "a|b", "", "2" }) && cellWin.Rows[0].IsHead && cellWin.BtnRow.IsVisible && !cellWin.BtnJoin.IsVisible);
                cellWin.SetCell(cellWin.Rows[1], 1, "Neu-\nUlm | West");
                Check("Zellen: Änderung steht im Text, Rest bleibt", cellWin.Text == cellText.Replace("| Ulm |", "| Neu- Ulm \\| West |"), Flatly(cellWin.Text));
                cellWin.Box.Undo();
                Check("Zellen: Rückgängig gilt auch in der Zellenansicht", cellWin.Text == cellText && cellWin.IsGrid && cellWin.Rows[1].Cells[1] == "Ulm");
                cellWin.Select(1, 1);
                cellWin.Cells.BeginEdit();
                await Task.Delay(100);
                var editing = cellWin.Cells.Columns[1].GetCellContent(cellWin.Rows[1]) as System.Windows.Controls.TextBox;
                if (editing != null) editing.Text = "Bonn";
                cellWin.CommitCell();
                Check("Zellen: im Feld ändern und übernehmen", editing != null && cellWin.Text == cellText.Replace("| Ulm |", "| Bonn |"), Flatly(cellWin.Text));
                cellWin.Box.Undo();
                cellWin.Select(1, 0);
                cellWin.Delete(rows: true);
                cellWin.Select(0, 1);
                cellWin.Delete(rows: false);
                Check("Zellen: Zeile und Spalte löschen", cellWin.Text == "Oben\r\n\r\n| Name | Nr |\r\n| --- | --- |\r\n| a\\|b | 2 |\r\n\r\nUnten" && cellWin.Cells.Columns.Count == 2, Flatly(cellWin.Text));
                Check("Zellen: ausgewählte Zelle kopieren", cellWin.SelectedMarkdown() == "| Nr |\r\n| --- |", Flatly(cellWin.SelectedMarkdown()));
                cellWin.Box.Undo();
                cellWin.Box.Undo();
                Check("Zellen: Löschen lässt sich rückgängig machen", cellWin.Text == cellText && cellWin.Rows.Count == 3 && cellWin.Cells.Columns.Count == 3);
                Check("Zellen: Spaltennamen wie in Excel", TextWindow.ColumnName(0) == "A" && TextWindow.ColumnName(25) == "Z" && TextWindow.ColumnName(26) == "AA");
                cellWin.Close();
                if (ocr)
                {
                    var grid = RenderTable();
                    Save(grid, Path.Combine(outDir, "testtabelle.png"));
                    var gridLines = await Ocr.RecognizeAsync(grid);
                    var gridMd = OcrTable.Find(gridLines)?.ToMarkdown();
                    Check("Tabelle: aus einem echten Bild gelesen", gridMd != null && gridMd.Contains("| Artikel | Menge | Preis |") && gridMd.Contains("| Roter Apfel | 35 | 1,20 € |") && gridMd.Contains("| Birne | 120 | 14,90 € |"), Flatly(gridMd) + "  statt  " + Flatly(Ocr.ToText(gridLines)));
                    var sheet = RenderSheet();
                    Save(sheet, Path.Combine(outDir, "testblatt.png"));
                    var sheetRead = RecognizedText.From(await Ocr.RecognizeTableAsync(sheet), sheet);
                    var sheetRows = OcrTable.ToTabs(sheetRead.Table ?? "")?.Split("\r\n") ?? Array.Empty<string>();
                    Check("Tabelle mit Gitterlinien: ohne Menü, Fußzeile, A B C und 1 2 3", sheetRows.Length == 5 && sheetRows[0] == "Firma\tBranche\tLand\tNote" && !string.Join(" ", sheetRows).Contains("Datei") && !string.Join(" ", sheetRows).Contains("Anzahl"), Flatly(sheetRead.Table));
                    Check("Tabelle mit Gitterlinien: enge Spalten bleiben getrennt", sheetRows.Any(r => r.StartsWith("Holzbau Muster GmbH\tSchreiner\t")) && sheetRows.All(r => r.Count(c => c == '\t') == 3), Flatly(sheetRead.Table));
                    Check("Tabelle mit Gitterlinien: Menü bleibt normaler Text", sheetRead.Text.Contains("Datei") && sheetRead.Table?.Contains("Datei") == true && !sheetRead.Table.Contains("| Datei"));
                    // Eine lange Liste in zwei Bildern, die letzte Zeile des ersten ist halb abgeschnitten
                    var listA = RenderList(1, 13);
                    listA = Img.Crop(listA, new Int32Rect(0, 0, listA.PixelWidth, listA.PixelHeight - 16));
                    var listB = RenderList(10, 20);
                    Save(listA, Path.Combine(outDir, "liste_1.png"));
                    var readA = RecognizedText.From(await Ocr.RecognizeTableAsync(listA), listA);
                    var readB = RecognizedText.From(await Ocr.RecognizeTableAsync(listB), listB);
                    var both = TableMerge.Join(new[] { readA.Rows, readB.Rows });
                    var numbers = both?.Rows.Skip(1).Select(r => r.Cells[1]).ToList();
                    Check("Tabellen verbinden: zwei echte Bilder ohne doppelte und fehlende Zeilen", numbers?.Count == 20 && numbers.Zip(Enumerable.Range(1, 20).Select(ListNumber)).All(p => p.First == p.Second || p.First == "") && numbers.Count(n => n == "") <= 1 /* „1111“ überliest Windows */, numbers == null ? $"{Flatly(readA.Table)} + {Flatly(readB.Table)}" : string.Join(" ", numbers));

                    // Lange Scrollaufnahme: wird in Streifen gelesen
                    var longList = RenderList(1, 110);
                    var tallRead = RecognizedText.From(await Ocr.RecognizeTableAsync(longList), longList);
                    var tallNumbers = tallRead.Rows?.Skip(1).Select(r => r.Cells[1]).ToList();
                    Check("Tabelle: lange Scrollaufnahme vollständig", longList.PixelHeight > 2600 && tallNumbers?.Count == 110 && tallNumbers.Zip(Enumerable.Range(1, 110).Select(ListNumber)).Count(p => p.First == p.Second) >= 105, $"{longList.PixelHeight} px, {tallNumbers?.Count} Zeilen, falsch: " + string.Join(" ", (tallNumbers ?? new()).Zip(Enumerable.Range(1, 110).Select(ListNumber)).Where(p => p.First != p.Second).Select(p => p.First + "≠" + p.Second)));

                    var sheetWin = new TextWindow(sheetRead.Text, sheetRead.Known, sheetRead.Table, sheetRead.Rows) { ShowActivated = false };
                    sheetWin.Show();
                    sheetWin.ShowTable();
                    sheetWin.ShowGrid(true);
                    sheetWin.Select(1, 1);
                    await Task.Delay(300);
                    var cutImage = (BitmapSource)sheetWin.SourceImage.Source;
                    var cut = cutImage == null ? null : Ocr.ToText(await Ocr.RecognizeAsync(cutImage));
                    Check("Zellen: der Bildausschnitt gehört zur Zelle", cut != null && cut.Contains("Schreiner") && !cut.Contains("Bayern"), cut);
                    var marked = sheetWin.Cells.Columns[1].GetCellContent(sheetWin.Rows[1])?.Parent as System.Windows.Controls.DataGridCell;
                    var frame = marked?.Template.FindName("Frame", marked) as System.Windows.Controls.Border;
                    Check("Zellen: die ausgewählte Zelle ist markiert", marked?.IsSelected == true && Equals(frame?.BorderBrush, Application.Current.FindResource("Accent")), $"Zelle {marked != null}, gewählt {marked?.IsSelected}, Zahl {sheetWin.Cells.SelectedCells.Count}, Rahmen {frame?.BorderBrush}");
                    SaveWindow(sheetWin, Path.Combine(outDir, "text_zellen.png"));
                    sheetWin.Select(1, 0);
                    sheetWin.Delete(rows: true);
                    sheetWin.Select(1, 1);
                    cutImage = (BitmapSource)sheetWin.SourceImage.Source;
                    cut = cutImage == null ? null : Ocr.ToText(await Ocr.RecognizeAsync(cutImage));
                    Check("Zellen: nach dem Löschen stimmt der Bildausschnitt noch", cut != null && cut.Contains("Elektriker"), cut);
                    sheetWin.Close();
                    Check("Tabelle: das Testbild mit Fließtext hat kein Gitter", OcrTable.Find(await Ocr.RecognizeAsync(sample), sample) == null);
                    Check("Tabelle: das Testbild mit Fließtext ist keine", OcrTable.Find(await Ocr.RecognizeAsync(sample)) == null);
                }

                // 4a2) Vorhandene Bilder öffnen
                var importFile = Path.Combine(outDir, "import.png");
                var opaque = ImageImport.Flat(sample); // das Testbild selbst hat Kanten mit Deckkraft 254
                File.WriteAllBytes(importFile, Img.Encode(opaque, "png"));
                var imported = ImageImport.FromFile(importFile);
                Check("Bild öffnen: PNG unverändert", SamePixels(imported, opaque) && MaxDifference(opaque, sample) <= 1);
                var clear = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 10, 20, 30, 0, 0, 0, 0, 255 }, 8);
                var whitened = ImageImport.Flat(clear);
                Check("Bild öffnen: Durchsichtiges wird weiß, nichts bleibt versteckt", PixelAt(whitened, 0, 0) == Colors.White && PixelAt(whitened, 1, 0) == Colors.Black);
                var turned = Path.Combine(outDir, "import_gedreht.jpg");
                var photoMeta = new BitmapMetadata("jpg");
                photoMeta.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
                var photo = new JpegBitmapEncoder();
                photo.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(sample, PixelFormats.Bgr24, null, 0), null, photoMeta, null));
                using (var fs = File.Create(turned)) photo.Save(fs);
                var upright = ImageImport.FromFile(turned);
                Check("Bild öffnen: gedrehtes Foto steht aufrecht", upright.PixelWidth == sample.PixelHeight && upright.PixelHeight == sample.PixelWidth, $"{upright.PixelWidth} × {upright.PixelHeight}");
                var broken = Path.Combine(outDir, "import_kaputt.png");
                File.WriteAllText(broken, "kein Bild");
                bool rejected = false;
                try { ImageImport.FromFile(broken); } catch (InvalidOperationException) { rejected = true; }
                Check("Bild öffnen: kaputte Datei gibt eine klare Meldung", rejected);
                Check("Bild öffnen: Terminal darf die Zwischenablage nicht öffnen", !AppCommands.IsAllowed(Actions.Clipboard) && !AppCommands.TryParse(new[] { "clipboard" }, out _));
                Check("Bild öffnen: kopierte Datei wird erkannt", ImageImport.FirstImage(new System.Collections.Specialized.StringCollection { "a.txt", "B.PNG" }) == "B.PNG");

                // 4b) Automatisches Schwärzen und Verkleinern für den MCP-Server
                var auto = Img.FillBlack(sample, hits.Select(h => h.Box));
                var hb = hits.First().Box;
                var ac = PixelAt(auto, (int)(hb.X + hb.Width / 2), (int)(hb.Y + hb.Height / 2));
                Check("MCP: automatisches Schwärzen", ac.R == 0 && ac.G == 0 && ac.B == 0, ac.ToString());
                var big = Img.FitWithin(shot.Image, 1568);
                Check("MCP: Verkleinern auf 1568 px", Math.Max(big.PixelWidth, big.PixelHeight) <= 1568, $"{big.PixelWidth}×{big.PixelHeight}");

                // 5) Editor mit Vorschlägen
                var editor = new EditorWindow(sample, hits, -1) { ShowActivated = false };
                editor.Show();
                await Task.Delay(800);
                SaveWindow(editor, Path.Combine(outDir, "editor_pruefung.png"));
                Check("Editor: ohne Markierungen = Originalpixel", ReferenceEquals(editor.Flatten(), sample));
                editor.Redact();
                var flat = editor.Flatten();
                var firstHit = hits.FirstOrDefault();
                if (firstHit != null)
                {
                    var c = PixelAt(flat, (int)(firstHit.Box.X + firstHit.Box.Width / 2), (int)(firstHit.Box.Y + firstHit.Box.Height / 2));
                    Check("Editor: Schwärzen landet im Bild", c.R < 10 && c.G < 10 && c.B < 10, c.ToString());
                }
                Check("Editor: Bildgröße bleibt erhalten", flat.PixelWidth == sample.PixelWidth && flat.PixelHeight == sample.PixelHeight);
                Save(flat, Path.Combine(outDir, "geschwaerzt.png"));
                await Task.Delay(300);
                SaveWindow(editor, Path.Combine(outDir, "editor_nach_schwaerzen.png"));
                Check("Editor: außerhalb der Markierungen pixelgleich", MaxDifference(Img.Crop(flat, new Int32Rect(0, 210, 760, 70)), Img.Crop(sample, new Int32Rect(0, 210, 760, 70))) == 0);
                // 5b) Verpixeln über einer Schwärzung darf das Original nicht wieder zeigen
                var fb = hits.First().Box;
                editor.PixelateRegion(new Int32Rect((int)fb.X + 4, (int)fb.Y + 4, (int)fb.Width - 8, (int)fb.Height - 8));
                bool AllBlack(BitmapSource b)
                {
                    for (int x = (int)fb.X + 6; x < fb.Right - 6; x += 3)
                    for (int y = (int)fb.Y + 6; y < fb.Bottom - 6; y += 3)
                    {
                        var c = PixelAt(b, x, y);
                        if (c.R > 10 || c.G > 10 || c.B > 10) return false;
                    }
                    return true;
                }
                Check("Editor: Testbild ist an dieser Stelle nicht schwarz", !AllBlack(sample));
                Check("Editor: Verpixeln zeigt Geschwärztes nicht wieder", AllBlack(editor.Flatten()));

                // 5c) Der „letzte Screenshot“ enthält die Schwärzung, auch ohne Kopieren/Speichern/Senden
                Check("Letzter Screenshot: Schwärzung bei offenem Editor", AllBlack(App.Instance.GetLatest()));
                Check("Editor: ungesicherte Markierungen erkannt", editor.HasUnsavedChanges);
                editor.Close();
                Check("Letzter Screenshot: Schwärzung nach dem Schließen", AllBlack(App.Instance.GetLatest()));

                // 5d) Prüfung vor dem Senden: Funde und Ausfälle halten das Senden an (Einstellungen nur im Speicher)
                App.Instance.Settings.CheckSensitiveBeforeSend = true;
                App.Instance.Settings.AllowMcp = true;
                var plain = new EditorWindow(sample) { ShowActivated = false };
                plain.Show();
                await Task.Delay(300);
                Check("Editor: unverändert = nichts ungesichert", !plain.HasUnsavedChanges);
                Ocr.SimulateFailure = true;
                Check("Senden: ohne Texterkennung nicht still senden", !await plain.CheckBeforeSend(sample, -1));
                var refused = await App.Instance.HandleMcpRequest("latest", "");
                Check("MCP: ohne Texterkennung wird nichts übergeben", !refused.Ok && refused.Data == null, refused.Error);
                Ocr.SimulateFailure = false;
                if (ocr)
                {
                Check("Senden: Funde halten das Senden an", !await plain.CheckBeforeSend(sample, -1));
                Check("Senden: nach der Prüfung geht es weiter", await plain.CheckBeforeSend(sample, -1));
                var given = await App.Instance.HandleMcpRequest("latest", "");
                Check("MCP: mit Texterkennung automatisch geschwärzt", given.Ok && given.Redacted == hits.Count, $"{given.Redacted} von {hits.Count}");
                }
                plain.Close();

                // 5d2) Offene Funde, Zwischenablage, Dateinamen
                var open = new EditorWindow(sample, hits, -1) { ShowActivated = false };
                open.Show();
                await Task.Delay(300);
                Check("Senden: offene Funde sperren das Senden", open.HasOpenFindings);
                open.CropTo(new Int32Rect(0, 0, sample.PixelWidth - 10, sample.PixelHeight - 10));
                Check("Zuschneiden: offene Funde werden danach neu geprüft", !open.HasOpenFindings && open.NeedsCheck);
                open.Undo();
                Check("Zuschneiden: rückgängig zeigt wieder das ganze Bild", open.Flatten().PixelWidth == sample.PixelWidth);
                open.Close();
                var decided = new EditorWindow(sample, hits, -1) { ShowActivated = false };
                decided.Show();
                await Task.Delay(300);
                decided.Redact();
                Check("Senden: nach dem Schwärzen wieder frei", !decided.HasOpenFindings && !decided.NeedsCheck);
                decided.Close();
                var put = PrivateClipboard.Private(d => d.SetText("geheim", TextDataFormat.UnicodeText));
                Check("Zwischenablage: Zurückgelegtes bleibt aus Verlauf und Cloud heraus", (string)put.GetData(DataFormats.UnicodeText) == "geheim"
                    && new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }.All(f => put.GetDataPresent(f)));
                var taken = Path.Combine(outDir, "belegt.png");
                File.WriteAllText(taken, "x");
                var next = EditorWindow.FreePath(taken, null);
                Check("Speichern: überschreibt keine fremde Datei", Path.GetFileName(next) == "belegt_2.png", Path.GetFileName(next));
                Check("Speichern: eigene Datei wird aktualisiert", EditorWindow.FreePath(taken, next) == next);
                File.Delete(taken);
                var strip = Img.FitWithin(Img.Crop(RenderPage(40, 4000), new Int32Rect(0, 0, 4, 4000)), 460);
                Check("Verkleinern: sehr schmales Bild behält mindestens einen Pixel", strip.PixelWidth >= 1 && strip.PixelHeight <= 461, $"{strip.PixelWidth}×{strip.PixelHeight}");

                // 5e) Anfragen einer KI: Tippen gibt den Bildschirm nicht frei
                const System.Windows.Input.ModifierKeys none = System.Windows.Input.ModifierKeys.None, ctrl = System.Windows.Input.ModifierKeys.Control;
                Check("MCP: Eingabe/Leertaste geben den Bildschirm nicht frei",
                    !SelectionOverlay.ConfirmsWholeMonitor(System.Windows.Input.Key.Enter, none, true) && !SelectionOverlay.ConfirmsWholeMonitor(System.Windows.Input.Key.Space, none, true));
                Check("MCP: Strg+Eingabe gibt den Bildschirm frei", SelectionOverlay.ConfirmsWholeMonitor(System.Windows.Input.Key.Enter, ctrl, true));
                Check("Auswahl: Eingabe = ganzer Monitor bei eigener Aufnahme", SelectionOverlay.ConfirmsWholeMonitor(System.Windows.Input.Key.Enter, none, false));

                // 5f) Verschieben, Löschen, Wiederholen, Schrittnummern
                var ed = new EditorWindow(sample) { ShowActivated = false };
                ed.Show();
                await Task.Delay(300);
                bool Dark(int x, int y) { var c = PixelAt(ed.Flatten(), x, y); return c.R < 10 && c.G < 10 && c.B < 10; }
                Check("Schritte: fortlaufend nummeriert", ed.AddStep(new Point(600, 40)) == 1 && ed.AddStep(new Point(660, 40)) == 2);
                ed.Undo();
                Check("Schritte: nach Rückgängig wieder die 2", ed.AddStep(new Point(660, 40)) == 2);
                ed.AddRedaction(new Rect(600, 120, 60, 40));
                Check("Verschieben: Balken liegt am Startplatz", Dark(630, 140) && !Dark(630, 230));
                await ed.CheckBeforeSend(sample, -1);
                Check("Verschieben: Markierung wird getroffen", ed.SelectAt(new Point(630, 140)) && !ed.SelectAt(new Point(500, 250)) && ed.SelectAt(new Point(630, 140)));
                ed.MoveSelected(new Vector(0, 90));
                Check("Verschieben: Balken ist gewandert", !Dark(630, 140) && Dark(630, 230));
                Check("Verschieben: vor dem Senden wird neu geprüft", ed.NeedsCheck);
                Check("Verschieben: Auswahlrahmen ist nicht im Bild", PixelAt(ed.Flatten(), 596, 206) == PixelAt(sample, 596, 206));
                SaveWindow(ed, Path.Combine(outDir, "editor_verschieben.png"));
                ed.Undo();
                Check("Rückgängig: Balken wieder am Startplatz", Dark(630, 140) && !Dark(630, 230));
                ed.Redo();
                Check("Wiederholen: Balken wieder verschoben", !Dark(630, 140) && Dark(630, 230));
                ed.SelectAt(new Point(630, 230));
                ed.DeleteSelected();
                Check("Löschen: Balken ist weg", !Dark(630, 230));
                ed.Undo();
                Check("Rückgängig: gelöschter Balken ist zurück", Dark(630, 230));
                ed.AddStep(new Point(700, 200));
                ed.Redo();
                Check("Wiederholen: nach neuer Markierung verworfen", Dark(630, 230));
                var widths = new List<double>();
                foreach (var size in new[] { 0, 1, 2 }) { ed.SetSize(size); widths.Add(ed.AddArrow(new Point(420, 70 + 50 * size), new Point(560, 70 + 50 * size))); ed.AddStep(new Point(480 + 50 * size, 245)); }
                Check("Strichstärke: drei Stufen", widths[0] < widths[1] && widths[1] < widths[2], string.Join(" / ", widths.Select(x => x.ToString("0.#"))));
                Save(ed.Flatten(), Path.Combine(outDir, "strichstaerke.png"));
                ed.PixelateRegion(new Int32Rect(30, 30, 100, 30));
                Check("Verschieben: verpixelte Stelle bleibt fest", !ed.SelectAt(new Point(60, 45)));
                ed.Close();

                // 5f2) Kreis, Linie, Freihand, Text ändern, Pfeiltasten
                var dr = new EditorWindow(sample) { ShowActivated = false };
                dr.Show();
                await Task.Delay(300);
                Check("Editor: kleines Bild ist ganz zu sehen", dr.FitsView, dr.ViewInfo);
                double shown = dr.ShownWidth;
                dr.SetZoom(2);
                await Task.Delay(100);
                Check("Editor: Zoom wirkt sofort", dr.ShownWidth > shown * 1.5, $"{shown:0} → {dr.ShownWidth:0}");
                dr.SetZoom(1);
                dr.SetSize(1);
                bool Drawn(int x, int y) => PixelAt(dr.Flatten(), x, y) != PixelAt(sample, x, y);
                dr.Draw("ellipse", true, new Point(600, 20), new Point(700, 60));
                Check("Kreis: mit Umschalt gleichmäßig", Drawn(650, 21) && Drawn(650, 118) && Drawn(601, 70) && Drawn(698, 70) && !Drawn(650, 70));
                Check("Kreis: Linie wird getroffen", dr.SelectAt(new Point(650, 21)));
                dr.Undo();
                Check("Kreis: Rückgängig", !Drawn(650, 21));
                dr.Draw("line", true, new Point(560, 200), new Point(640, 204), new Point(720, 206));
                Check("Linie: mit Umschalt waagerecht", Drawn(640, 200) && Drawn(718, 200) && !Drawn(718, 208));
                dr.Draw("line", false, new Point(600, 250), new Point(602, 251));
                Check("Linie: ein Zucken der Maus zeichnet nichts", !Drawn(601, 250));
                dr.Draw("pen", false, new Point(560, 100), new Point(600, 140), new Point(640, 100), new Point(680, 140));
                Check("Freihand: folgt der Maus", Drawn(580, 120) && Drawn(620, 120) && Drawn(660, 120) && !Drawn(620, 104));
                Check("Freihand: Linie wird getroffen", dr.SelectAt(new Point(620, 120)));
                dr.Nudge(0, 10); dr.Nudge(0, 10);
                Check("Pfeiltasten: Markierung wandert", !Drawn(600, 140) && Drawn(600, 160));
                dr.Undo();
                Check("Pfeiltasten: mehrere Schritte, einmal rückgängig", Drawn(600, 140) && !Drawn(600, 160));

                List<string> Labels() => dr.Board.Children.OfType<TextBlock>().Where(l => l.IsVisible).Select(l => l.Text).ToList();
                dr.TypeText(new Point(420, 40), "Falsch");
                await dr.CheckBeforeSend(Img.Crop(sample, new Int32Rect(0, 200, 760, 80)), -1);
                var spot = dr.Board.Children.OfType<TextBlock>().Single();
                double left = Canvas.GetLeft(spot), top = Canvas.GetTop(spot);
                dr.TypeText(new Point(430, 40), "Richtig");
                var edited = dr.Board.Children.OfType<TextBlock>().Single();
                Check("Text ändern: ersetzt den alten an derselben Stelle", Labels().SequenceEqual(new[] { "Richtig" }) && Canvas.GetLeft(edited) == left && Canvas.GetTop(edited) == top);
                Check("Text ändern: vor dem Senden wird neu geprüft", dr.NeedsCheck);
                dr.Undo();
                Check("Text ändern: Rückgängig bringt den alten Text", Labels().SequenceEqual(new[] { "Falsch" }));
                dr.Redo();
                Check("Text ändern: Wiederholen", Labels().SequenceEqual(new[] { "Richtig" }));
                Save(dr.Flatten(), Path.Combine(outDir, "zeichnen.png"));
                SaveWindow(dr, Path.Combine(outDir, "editor_zeichnen.png"));
                dr.TypeText(new Point(430, 40), "");
                Check("Text ändern: leerer Text löscht", Labels().Count == 0);
                dr.Close();

                // 5f3) Vorhandene Markierungen ändern
                var ch = new EditorWindow(sample) { ShowActivated = false };
                ch.Show();
                await Task.Delay(300);
                ch.SetZoom(1);
                ch.SetSize(1);
                Color At(int x, int y) => PixelAt(ch.Flatten(), x, y);
                bool Changed(int x, int y) => At(x, y) != PixelAt(sample, x, y);
                Brush blue = new SolidColorBrush(Color.FromRgb(0x4A, 0x9E, 0xFF));
                bool IsBlue(int x, int y) { var c = At(x, y); return c.B > 200 && c.R < 120; }
                ch.Draw("rect", false, new Point(560, 20), new Point(640, 80));
                Check("Griffe: ohne Auswahl keine", !ch.DragGrip(new Point(640, 80), new Point(700, 120)));
                ch.SelectAt(new Point(561, 50));
                Check("Griffe: gehören nicht zum Bild", At(556, 16) == PixelAt(sample, 556, 16) && At(643, 83) == PixelAt(sample, 643, 83));
                Check("Griffe: Ecke ziehen ändert die Größe", ch.DragGrip(new Point(640, 80), new Point(720, 120)) && Changed(719, 100) && Changed(561, 50) && !Changed(639, 50));
                ch.Undo();
                Check("Griffe: Rückgängig bringt die alte Größe", Changed(639, 50) && !Changed(719, 100));
                ch.Redo();
                Check("Griffe: Wiederholen", Changed(719, 100) && !Changed(639, 50));
                ch.SelectAt(new Point(719, 100));
                ch.DragGrip(new Point(560, 20), new Point(740, 180));
                Check("Griffe: über die feste Ecke hinaus", Changed(721, 150) && Changed(739, 150) && !Changed(561, 50));
                ch.DragGrip(new Point(740, 180), new Point(600, 130), shift: true);
                Check("Griffe: mit Umschalt gleichmäßig", Changed(601, 180) && Changed(660, 239) && !Changed(660, 180));
                ch.Restyle(blue, null);
                Check("Farbe ändern: Rechteck wird blau", IsBlue(601, 180));
                ch.Undo();
                Check("Farbe ändern: Rückgängig", !IsBlue(601, 180) && Changed(601, 180));
                ch.Undo(); ch.Undo(); ch.Undo(); ch.Undo();
                Check("Ändern: Rückgängig bis zum leeren Bild", !ch.Board.Children.OfType<System.Windows.Shapes.Rectangle>().Any() && SamePixels(ch.Flatten(), sample));

                ch.Draw("line", false, new Point(560, 40), new Point(640, 40));
                ch.SelectAt(new Point(600, 40));
                ch.Nudge(0, 10);
                Check("Griffe: Ende einer verschobenen Linie", ch.DragGrip(new Point(640, 50), new Point(640, 130)) && Changed(600, 90) && !Changed(630, 50));
                ch.Undo(); ch.Undo(); ch.Undo();
                ch.AddArrow(new Point(560, 200), new Point(700, 200));
                ch.SelectAt(new Point(600, 200));
                bool thin = !Changed(600, 203);
                ch.SetSize(2); ch.Restyle(null, 2);
                Check("Strichstärke ändern: Pfeil wird kräftiger", thin && Changed(600, 202));
                ch.Restyle(blue, null);
                Check("Farbe ändern: Pfeil samt Spitze", IsBlue(600, 200) && IsBlue(692, 200));
                ch.Undo(); ch.Undo(); ch.Undo();

                ch.AddRedaction(new Rect(600, 40, 60, 40));
                ch.SelectAt(new Point(630, 60));
                ch.Restyle(blue, null); ch.Restyle(null, 0);
                Check("Farbe ändern: Schwärzung bleibt schwarz", At(630, 60) == Colors.Black);
                await ch.CheckBeforeSend(Img.Crop(sample, new Int32Rect(0, 200, 760, 80)), -1);
                ch.DragGrip(new Point(660, 80), new Point(630, 60));
                Check("Griffe: verkleinerte Schwärzung wird vor dem Senden neu geprüft", ch.NeedsCheck && At(610, 50) == Colors.Black && !Changed(650, 70));
                ch.Undo(); ch.Undo();

                ch.SetSize(1);
                ch.AddStep(new Point(600, 60));
                ch.SelectAt(new Point(600, 60));
                ch.Duplicate();
                Check("Verdoppeln: Schrittnummer zählt weiter", ch.AddStep(new Point(700, 60)) == 3 && Changed(616, 76 + 10));
                ch.TypeText(new Point(560, 200), "Hallo");
                ch.SelectAt(new Point(570, 200));
                ch.Restyle(blue, null); ch.Duplicate();
                Check("Verdoppeln: Text mit Farbe", ch.Board.Children.OfType<TextBlock>().Count(t => t.Text == "Hallo" && t.Foreground == blue) == 2);
                ch.Draw("ellipse", false, new Point(660, 120), new Point(740, 180));
                ch.SelectTool("move");
                ch.SelectAt(new Point(700, 121));
                ch.SetZoom(0.8);
                await Task.Delay(100);
                SaveWindow(ch, Path.Combine(outDir, "editor_griffe.png"));
                ch.Draw("pen", false, new Point(480, 220), new Point(500, 240), new Point(520, 220), new Point(540, 240));
                ch.SelectAt(new Point(500, 240));
                Check("Griffe: Freihand hat keine, Farbe geht", !ch.DragGrip(new Point(480, 220), new Point(400, 220)));
                ch.Restyle(blue, null);
                Check("Farbe ändern: Freihand", IsBlue(490, 230));
                ch.Close();

                // 5f4) Hervorheben und Verkleinern
                var sp = new EditorWindow(sample) { ShowActivated = false };
                sp.Show();
                await Task.Delay(300);
                sp.SetZoom(1);
                Color Now(int x, int y) => PixelAt(sp.Flatten(), x, y);
                bool Bright(int x, int y) => Now(x, y) == PixelAt(sample, x, y);
                bool Dimmed(int x, int y) => PixelAt(sample, x, y).G > 240 && Now(x, y).G is > 90 and < 140;
                sp.Draw("spot", false, new Point(560, 20), new Point(640, 100));
                Check("Hervorheben: Stelle bleibt hell, der Rest wird dunkler", Bright(600, 60) && Bright(562, 22) && Dimmed(550, 60) && Dimmed(700, 200) && Dimmed(2, 2));
                sp.Draw("spot", false, new Point(620, 60), new Point(720, 140));
                Check("Hervorheben: mehrere Stellen, auch überlappend", Bright(600, 60) && Bright(630, 80) && Bright(700, 120) && Dimmed(700, 40));
                sp.AddRedaction(new Rect(660, 80, 20, 20));
                sp.AddRedaction(new Rect(560, 200, 40, 40));
                Check("Hervorheben: Schwärzungen bleiben schwarz und anklickbar", Now(670, 90) == Colors.Black && Now(580, 220) == Colors.Black && sp.SelectAt(new Point(670, 90)) && sp.DragGrip(new Point(680, 100), new Point(690, 110)));
                sp.Undo();
                sp.SelectTool("move");
                sp.SelectAt(new Point(600, 40));
                sp.Restyle(blue, null); sp.Restyle(null, 2);
                Check("Hervorheben: Farbe und Strichstärke ändern nichts", Bright(600, 40));
                sp.MoveSelected(new Vector(0, 140));
                Check("Hervorheben: verschieben", Dimmed(600, 40) && Bright(620, 230));
                sp.DragGrip(new Point(640, 240), new Point(660, 260));
                Check("Hervorheben: Griffe ändern die Größe", Bright(655, 255) && Dimmed(670, 255));
                sp.Duplicate();
                Check("Hervorheben: verdoppeln", Bright(670, 270));
                SaveWindow(sp, Path.Combine(outDir, "editor_hervorheben.png"));
                for (int i = 0; i < 7; i++) sp.Undo(); sp.Board.UpdateLayout();
                Check("Hervorheben: Rückgängig bis zum Original", SamePixels(sp.Flatten(), sample) && sp.Board.Children.Count == 1, $"{sp.Board.Children.Count} Elemente");
                sp.Redo();
                Check("Hervorheben: Wiederholen", Bright(600, 60) && Dimmed(550, 60));
                Check("Hervorheben: Prüfung sieht das helle Bild", SamePixels(sp.Flatten(dim: false), sample) && Dimmed(550, 60));
                if (ocr)
                {
                    Check("Hervorheben: sensible Daten werden auch abgedunkelt gefunden", Ocr.FindSensitive(await Ocr.RecognizeAsync(sp.Flatten())).Count >= hits.Count);
                    var night = Img.Pixels(sample);
                    for (int i = 0; i < night.Length; i++) if (i % 4 != 3) night[i] = (byte)(255 - night[i]);
                    var dark = new EditorWindow(FromBgra(sample.PixelWidth, sample.PixelHeight, night)) { ShowActivated = false };
                    dark.Show();
                    dark.Draw("spot", false, new Point(560, 20), new Point(640, 100));
                    Check("Hervorheben: auch auf dunklem Grund", Ocr.FindSensitive(await Ocr.RecognizeAsync(dark.Flatten())).Count >= hits.Count);
                    dark.Close();
                }
                Save(sp.Flatten(), Path.Combine(outDir, "hervorheben.png"));

                Check("Verkleinern: Auswahl je nach Breite", EditorWindow.ScaleChoices(760).Count == 2 && EditorWindow.ScaleChoices(1300).Select(c => c.Width).SequenceEqual(new[] { 975, 650, 1200, 800 }));
                sp.ScaleToWidth(380);
                var half = sp.Flatten();
                Check("Verkleinern: halbe Größe samt Markierung", half.PixelWidth == 380 && half.PixelHeight == 140 && PixelAt(half, 300, 30) == PixelAt(sample, 600, 60) && PixelAt(half, 270, 30).G is > 90 and < 140);
                sp.ScaleToWidth(900);
                Check("Verkleinern: vergrößert nie", sp.Flatten().PixelWidth == 380);
                sp.Undo();
                Check("Verkleinern: Rückgängig bringt die volle Auflösung", sp.Flatten().PixelWidth == 760 && Bright(600, 60) && Dimmed(550, 60));
                sp.CropTo(new Int32Rect(540, 0, 200, 200));
                Check("Hervorheben: Zuschneiden behält die Abdunklung", Now(60, 60) == PixelAt(sample, 600, 60) && Now(5, 60).G is > 90 and < 140 && sp.Board.Children.Count == 1);
                sp.Close();
                // 5g) Auswahl: Fenstererkennung und Lupe (ohne die Auswahl auf dem Bildschirm zu öffnen)
                var wins = new[] { new Int32Rect(200, 40, 300, 200), new Int32Rect(0, 0, 760, 280) };
                Check("Fenstererkennung: vorderstes Fenster gewinnt", SelectionOverlay.WindowAt(wins, new Point(250, 100)) == wins[0]);
                Check("Fenstererkennung: Rest gehört dem hinteren", SelectionOverlay.WindowAt(wins, new Point(500, 100)) == wins[1] && SelectionOverlay.WindowAt(wins, new Point(760, 100)) == null);
                Check("Fenstererkennung: Fenster liegen im Bild", shot.Windows.All(r => r.X >= 0 && r.Y >= 0 && r.X + r.Width <= shot.Image.PixelWidth && r.Y + r.Height <= shot.Image.PixelHeight), $"{shot.Windows.Count} Fenster");
                Check("Fenstererkennung: Anfrage einer KI nur mit Strg+Klick",
                    !SelectionOverlay.ClickTakesWindow(none, true) && SelectionOverlay.ClickTakesWindow(ctrl, true) && SelectionOverlay.ClickTakesWindow(none, false));
                var probe = Img.FillBlack(sample, new[] { new Rect(210, 60, 1, 1) });
                var over = SelectionOverlay.RenderPreview(new ScreenShot { Image = probe, Windows = wins }, new Point(210, 60));
                Save(over, Path.Combine(outDir, "auswahl.png"));
                // Lupe sitzt bei +16/+20 plus 1 px Rahmen, ihre Mitte bei 63/63
                var mid = PixelAt(over, 210 + 17 + 61, 60 + 21 + 61);
                var beside = PixelAt(over, 210 + 17 + 73, 60 + 21 + 73);
                Check("Lupe: zeigt den Pixel unter dem Mauszeiger in der Mitte", mid.G < 90 && beside.G > 200, $"Mitte {mid}, daneben {beside}");
                Check("Farbe: Wert unter dem Mauszeiger", SelectionOverlay.ColorAt(FromBgra(2, 1, new byte[] { 1, 2, 3, 255, 0x28, 0x8C, 0xF2, 255 }), new Point(1, 0)) is { } orange && SelectionOverlay.Hex(orange) == "#F28C28"
                    && SelectionOverlay.Hex(SelectionOverlay.ColorAt(probe, new Point(210, 60)).Value) == "#000000" && SelectionOverlay.ColorAt(probe, new Point(-1, 5)) == null && SelectionOverlay.ColorAt(probe, new Point(probe.PixelWidth, 5)) == null);
                Check("Farbe: C bei Anfragen von außen gesperrt", SelectionOverlay.CopiesColor(System.Windows.Input.Key.C, none, false) && !SelectionOverlay.CopiesColor(System.Windows.Input.Key.C, none, true) && !SelectionOverlay.CopiesColor(System.Windows.Input.Key.V, none, false));
                Check("Auswahl: Fenster hell, Umgebung abgedunkelt", PixelAt(over, 480, 230).G > 200 && PixelAt(over, 700, 230).G < 140);

                // Nachjustieren vor der Aufnahme
                var box = new Int32Rect(100, 50, 200, 100);
                Check("Nachjustieren: Kanten, Ecken, Inneres, außerhalb",
                    SelectionOverlay.GripAt(box, new Point(102, 100), 7) == SelectionOverlay.Grip.Left && SelectionOverlay.GripAt(box, new Point(298, 149), 7) == (SelectionOverlay.Grip.Right | SelectionOverlay.Grip.Bottom)
                    && SelectionOverlay.GripAt(box, new Point(200, 100), 7) == SelectionOverlay.Grip.Move && SelectionOverlay.GripAt(box, new Point(320, 100), 7) == SelectionOverlay.Grip.None);
                Check("Nachjustieren: verschieben bleibt im Bild", SelectionOverlay.Adjusted(box, SelectionOverlay.Grip.Move, 900, -900, 760, 280) == new Int32Rect(560, 0, 200, 100));
                Check("Nachjustieren: Kante ziehen, Mindestgröße",
                    SelectionOverlay.Adjusted(box, SelectionOverlay.Grip.Left, -10, 5, 760, 280) == new Int32Rect(90, 50, 210, 100)
                    && SelectionOverlay.Adjusted(box, SelectionOverlay.Grip.Right | SelectionOverlay.Grip.Bottom, -900, 900, 760, 280) == new Int32Rect(100, 50, 4, 230));
                Save(SelectionOverlay.RenderPreview(new ScreenShot { Image = sample, Windows = wins }, new Point(420, 60), new Int32Rect(60, 40, 300, 180)), Path.Combine(outDir, "auswahl_nachjustieren.png"));

                // Letzter Bereich, auch bei einem Monitor links vom Hauptmonitor
                var shifted = new ScreenShot { Image = sample, Left = -300, Top = 10 };
                SelectionOverlay.LastArea = new Int32Rect(-200, 60, 200, 100);
                Check("Letzter Bereich: gleiche Stelle auf dem Bildschirm", SelectionOverlay.LastInImage(shifted) == new Int32Rect(100, 50, 200, 100));
                SelectionOverlay.LastArea = new Int32Rect(400, 60, 200, 100);
                Check("Letzter Bereich: nicht mehr ganz sichtbar → nicht angeboten", SelectionOverlay.LastInImage(shifted) == null);
                SelectionOverlay.LastArea = null;

                // Befehle im Terminal
                bool Parses(string arg, string expected) => AppCommands.TryParse(new[] { arg }, out var c) && c == expected;
                Check("Befehle: bekannte", Parses("region", Actions.Region) && Parses("AI", Actions.Claude) && Parses("settings", AppCommands.Settings) && AppCommands.TryParse(Array.Empty<string>(), out var noCommand) && noCommand == null);
                Check("Befehle: nichts ohne Auswahl aufnehmen", !AppCommands.TryParse(new[] { "fullscreen" }, out _) && !AppCommands.TryParse(new[] { "window" }, out _)
                    && !AppCommands.IsAllowed(Actions.Fullscreen) && !AppCommands.IsAllowed(Actions.Window) && !AppCommands.IsAllowed(Actions.Delayed) && !AppCommands.IsAllowed(null));
                Check("Befehle: Unbekanntes zeigt die Hilfe", !AppCommands.TryParse(new[] { "--help" }, out _) && !AppCommands.TryParse(new[] { "region", "x" }, out _) && AppCommands.Help.Contains("glut region"));
                string received = null;
                var pipeName = "Glut.Selftest." + Environment.ProcessId;
                using (var bridge = new McpBridge((cmd, mode, _) => { received = cmd + ":" + mode; return Task.FromResult(new McpReply { Ok = mode == Actions.Region }); }, pipeName))
                {
                    bridge.Start();
                    Check("Befehle: Weitergabe an das laufende Glut", await Task.Run(() => AppCommands.TrySend(Actions.Region, pipeName)) && received == "app:region", received ?? "nichts angekommen");
                    Check("Befehle: Ablehnung wird erkannt", !await Task.Run(() => AppCommands.TrySend("fullscreen", pipeName)));
                }

                // Startmenü (Verknüpfung nur im Testordner)
                var link = Path.Combine(outDir, "Glut-Test.lnk");
                File.Delete(link);
                StartMenu.Set(true, link);
                Check("Startmenü: Verknüpfung anlegen", StartMenu.IsEnabled(link), StartMenu.Target(link) ?? "fehlt");
                StartMenu.Set(false, link);
                Check("Startmenü: Verknüpfung entfernen", !File.Exists(link) && !StartMenu.IsEnabled(link));

                // Willkommensfenster
                AppSettings.Load(Path.Combine(outDir, "gibt-es-nicht.json"));
                Check("Willkommen: nur beim ersten Start", AppSettings.FirstRun);
                Lang.Set(Lang.De);
                var welcome = new WelcomeWindow(new[] { "Strg+Umschalt+1 (Bereich aufnehmen)" }) { ShowActivated = false };
                welcome.Show();
                await Task.Delay(500);
                SaveWindow(welcome, Path.Combine(outDir, "willkommen.png"));
                Check("Willkommen: Updates nicht vorausgewählt", ((CheckBox)welcome.FindName("ChkUpdates")).IsChecked == new AppSettings().CheckForUpdates || App.Instance.Settings.CheckForUpdates);
                welcome.Close();

                // Update-Hinweis (Vergleich ohne Netz)
                Check("Update: Version aus der Weiterleitung", UpdateCheck.VersionFrom(new Uri("https://github.com/a/b/releases/tag/v1.10.2")) == new Version(1, 10, 2)
                    && UpdateCheck.VersionFrom(new Uri("https://github.com/login")) == null && UpdateCheck.VersionFrom(null) == null);
                Check("Update: Vergleich", UpdateCheck.IsNewer(new Version(0, 10, 0), new Version(0, 9, 1)) && !UpdateCheck.IsNewer(UpdateCheck.Current, UpdateCheck.Current) && !UpdateCheck.IsNewer(new Version(0, 1, 0), UpdateCheck.Current));
                var day = new DateTime(2026, 1, 2, 12, 0, 0);
                Check("Update: höchstens einmal täglich und nur auf Wunsch", !new AppSettings().CheckForUpdates && UpdateCheck.IsDue(null, day) && !UpdateCheck.IsDue(day.AddHours(-3), day) && UpdateCheck.IsDue(day.AddHours(-25), day));
                try { var online = await UpdateCheck.LatestAsync(); Check("Update: Abfrage bei GitHub", true, $"neueste Version {online}"); }
                catch (Exception ex) { Skip("Update: Abfrage bei GitHub", ex.Message); }

                // 5h) Verlauf im Arbeitsspeicher
                var history = App.Instance.History;
                var cfg = App.Instance.Settings;
                cfg.HistorySize = 10;
                cfg.CheckSensitiveBeforeSend = false;
                cfg.AllowMcpHistory = false;
                history.Remove(history.Shots.Select(x => x.Id).ToList());
                Check("Verlauf: leeren", history.Shots.Count == 0 && App.Instance.GetLatest() == null);
                var harmless = Img.Crop(sample, new Int32Rect(0, 200, 760, 80));
                App.Instance.SetLatest(sample);
                App.Instance.SetLatest(harmless);
                int oldId = history.Shots[1].Id, newId = history.Shots[0].Id;
                Check("Verlauf: neuester zuerst", history.Shots.Count == 2 && ReferenceEquals(App.Instance.GetLatest(), harmless));

                Check("MCP: Verlauf ist ohne Erlaubnis gesperrt",
                    !(await App.Instance.HandleMcpRequest("list", "")).Ok && !(await App.Instance.HandleMcpRequest("get", "", oldId)).Ok && !(await App.Instance.HandleMcpRequest("text", "", oldId)).Ok);
                var unknown = await App.Instance.HandleMcpRequest("get", "", 99999);
                Check("MCP: ohne Erlaubnis bleibt offen, welche Nummern es gibt", unknown.Error == (await App.Instance.HandleMcpRequest("get", "", oldId)).Error);
                Check("MCP: der letzte Screenshot geht auch mit Nummer", (await App.Instance.HandleMcpRequest("get", "", newId)).Id == newId);
                cfg.AllowMcpHistory = true;
                var listed = await App.Instance.HandleMcpRequest("list", "");
                Check("MCP: Verlauf auflisten", listed.Ok && listed.Data == null && listed.Shots.Select(x => x.Id).SequenceEqual(new[] { newId, oldId }));
                var older = await App.Instance.HandleMcpRequest("get", "", oldId);
                Check("MCP: älteren Screenshot abrufen", older.Ok && older.OriginalHeight == sample.PixelHeight);
                Check("MCP: unbekannte Nummer", !(await App.Instance.HandleMcpRequest("get", "", 99999)).Ok);
                cfg.AllowMcp = false;
                Check("MCP: Hauptschalter sperrt auch den Verlauf", !(await App.Instance.HandleMcpRequest("list", "")).Ok);
                cfg.AllowMcp = true;

                var hw = new HistoryWindow { ShowActivated = false };
                hw.Show();
                hw.Select(new[] { newId, oldId });
                var ready = await hw.PrepareSend(-1);
                Check("Mehrere senden: ältestes Bild zuerst", ready?.Count == 2 && ReferenceEquals(ready[0], sample) && ReferenceEquals(ready[1], harmless));
                cfg.CheckSensitiveBeforeSend = true;
                Ocr.SimulateFailure = true;
                Check("Mehrere senden: ohne Texterkennung nicht still senden", await hw.PrepareSend(-1) == null && hw.IsWaiting);
                var noText = await App.Instance.HandleMcpRequest("text", "", oldId);
                Check("MCP: ohne Texterkennung kein Text", !noText.Ok && noText.Text == null);
                Ocr.SimulateFailure = false;
                if (ocr)
                {
                    Check("Mehrere senden: Funde halten das Senden an", await hw.PrepareSend(-1) == null && hw.IsWaiting);
                    var red = hw.RedactPending();
                    Check("Mehrere senden: nur das betroffene Bild wird geschwärzt", red.Count == 2 && AllBlack(red[0]) && ReferenceEquals(red[1], harmless));
                    var read = await App.Instance.HandleMcpRequest("text", "", oldId);
                    Check("MCP: Text ohne sensible Daten", read.Ok && read.Data == null && read.Redacted > 0 && read.Text.Contains("Normaler") && !read.Text.Contains("example") && !read.Text.Contains("sk-ant") && !read.Text.Contains("1234567"),
                        read.Text?.Replace("\r\n", " | "));
                }
                if (ocr)
                {
                    var (allText, knownHits, _) = await hw.ReadSelected();
                    Check("Verlauf: Text mehrerer Screenshots mit Uhrzeit, Funde dabei", System.Text.RegularExpressions.Regex.Matches(allText, @"(?m)^--- \d\d:\d\d:\d\d ---").Count == 2 && allText.Contains("Normaler") && knownHits.Count > 0, allText.Replace("\r\n", " | "));
                    var cleaned = TextCheck.Replace(allText, TextCheck.Find(allText, knownHits));
                    Check("Verlauf: Uhrzeiten bleiben, sensible Daten verschwinden", !cleaned.Contains("example") && !cleaned.Contains("sk-ant") && !cleaned.Contains("1234567") && System.Text.RegularExpressions.Regex.Matches(cleaned, @"(?m)^--- \d\d:\d\d:\d\d ---").Count == 2, cleaned.Replace("\r\n", " | "));
                }
                Check("Suche: Wörter in beliebiger Reihenfolge, Lesefehler verziehen", ShotSearch.Matches("Land: Bayem\r\nMüller GmbH 1O5", "105 muller BAYERN") && ShotSearch.Matches("Straße", "strasse") && !ShotSearch.Matches("Land: Bayern", "Bayern Hessen"));
                if (ocr)
                {
                    cfg.CheckSensitiveBeforeSend = false;
                    hw.SearchBox.Text = "nurhierwort";
                    hw.SearchBox.Text = "example"; // die neue Eingabe ersetzt die laufende Suche
                    await hw.Searching;
                    Check("Suche: zeigt nur passende Screenshots", hw.List.Items.Count == 1 && ((ShotView)hw.List.Items[0]).Id == oldId, $"{hw.List.Items.Count} Treffer");
                    Check("Suche: Ausgeblendetes wird nicht mitgesendet", (await hw.PrepareSend(-1))?.Count == 1);
                    SaveWindow(hw, Path.Combine(outDir, "verlauf_suche.png"));
                    hw.SearchBox.Text = "nurhierwort";
                    await hw.Searching;
                    Check("Suche: ohne Treffer leer, Verlauf bleibt", hw.List.Items.Count == 0 && hw.EmptyText.IsVisible && history.Shots.Count == 2 && hw.BtnClear.IsEnabled);
                    hw.SearchBox.Clear();
                    await hw.Searching;
                    Check("Suche: geleert zeigt wieder alle", hw.List.Items.Count == 2);
                    hw.Select(new[] { newId, oldId });
                    cfg.CheckSensitiveBeforeSend = true;
                    Check("Suche: danach hält ein Fund das Senden wieder an", await hw.PrepareSend(-1) == null && hw.IsWaiting);
                }
                var (folder, format) = (cfg.SaveFolder, cfg.Format);
                cfg.SaveFolder = Path.Combine(outDir, "speichern_" + Guid.NewGuid().ToString("N"));
                cfg.Format = "png";
                var files = hw.SaveSelected().Concat(hw.SaveSelected()).ToList();
                Check("Verlauf: Speichern ohne Überschreiben, ältester zuerst", files.Distinct().Count() == 4 && files.All(File.Exists)
                    && SamePixels(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(files[0]))), sample), string.Join(" ", files.Select(Path.GetFileName)));
                Directory.Delete(cfg.SaveFolder, true);
                (cfg.SaveFolder, cfg.Format) = (folder, format);
                await Task.Delay(400);
                SaveWindow(hw, Path.Combine(outDir, "verlauf.png"));
                // Vergleich in einem Bild
                var joined = hw.CompareSelected();
                Check("Vergleich: breite Bilder untereinander, ältestes oben", joined.PixelWidth == sample.PixelWidth && joined.PixelHeight == sample.PixelHeight + harmless.PixelHeight + 2 * Collage.Header + Collage.Gap
                    && SamePixels(Img.Crop(joined, new Int32Rect(0, Collage.Header, sample.PixelWidth, sample.PixelHeight)), sample)
                    && SamePixels(Img.Crop(joined, new Int32Rect(0, joined.PixelHeight - harmless.PixelHeight, harmless.PixelWidth, harmless.PixelHeight)), harmless));
                Save(joined, Path.Combine(outDir, "vergleich.png"));
                var slim = Img.Crop(sample, new Int32Rect(0, 0, 100, 280));
                var slimPair = Collage.Compare(new[] { (slim, "1 · 12:00:00"), (slim, "2 · 12:00:05") });
                Check("Vergleich: schmale Bilder nebeneinander, Kopfzeile passt", slimPair.PixelWidth == 2 * Collage.MinCell + Collage.Gap && slimPair.PixelHeight == 280 + Collage.Header
                    && SamePixels(Img.Crop(slimPair, new Int32Rect(Collage.MinCell + Collage.Gap, Collage.Header, 100, 280)), slim));
                Save(slimPair, Path.Combine(outDir, "vergleich_schmal.png"));
                if (ocr)
                {
                    Check("Vergleich: Kopfzeile löst keinen Fund aus", Ocr.FindSensitive(await Ocr.RecognizeAsync(Collage.Compare(new[] { (harmless, "1 · 09:03:22"), (harmless, "2 · 17:01:23") }))).Count == 0);
                    Check("Vergleich: sensible Daten werden weiter gefunden", Ocr.FindSensitive(await Ocr.RecognizeAsync(joined)).Count >= hits.Count);
                }
                var bigShot = FromBgra(3000, 5000, new byte[3000 * 5000 * 4]);
                Check("Vergleich: zu große Ergebnisse werden abgelehnt", Collage.Compare(new[] { (bigShot, "1"), (bigShot, "2"), (bigShot, "3") }) == null);

                hw.Select(new[] { newId });
                Check("Mehrere senden: neue Auswahl verwirft die wartende", !hw.IsWaiting);

                HistoryWindow.Open(oldId);
                var reopened = history.Find(oldId).Editor;
                Check("Verlauf: Öffnen erzeugt keinen zweiten Eintrag", reopened != null && history.Shots.Count == 2 && history.Latest.Id == oldId);
                history.Remove(new[] { oldId });
                Check("Verlauf: offener Editor bleibt im Verlauf", history.Find(oldId) != null);
                reopened.AddRedaction(fb);
                Check("Verlauf: zeigt den Stand des offenen Editors", AllBlack(history.Find(oldId).Image));
                reopened.Close();
                Check("Verlauf: kein ungeschwärztes Original übrig", history.Shots.Count == 2 && AllBlack(history.Find(oldId).Image) && !history.Shots.Any(x => ReferenceEquals(x.Image, sample)));
                if (ocr)
                {
                    hw.SearchBox.Text = "example";
                    await hw.Searching;
                    Check("Suche: nachträglich Geschwärztes wird nicht mehr gefunden", hw.List.Items.Count == 0, $"{hw.List.Items.Count} Treffer");
                    hw.SearchBox.Clear();
                }
                cfg.HistorySize = 2;
                App.Instance.SetLatest(Img.Crop(sample, new Int32Rect(0, 0, 50, 50)));
                Check("Verlauf: Obergrenze wirft das älteste hinaus", history.Shots.Count == 2 && history.Find(newId) == null && history.Find(oldId) != null);
                hw.Close();
                cfg.HistorySize = 10;

                // 5i) Einfügen hört auf, sobald ein anderes Fenster vorn ist
                int pastes = 0;
                int finished = await ClaudeSender.PasteAll(3, () => pastes < 2, _ => { pastes++; return Task.CompletedTask; });
                Check("Mehrere senden: Stopp bei Fensterwechsel", finished == 2 && pastes == 2);

                // 5j) Neue Aktion nach einem Update überschreibt keinen eigenen Hotkey
                var upd = new AppSettings();
                upd.Hotkeys.Remove(Actions.History);
                upd.AddMissingHotkeys();
                var hkNew = upd.Hotkeys[Actions.History].ToString();
                upd.Hotkeys.Remove(Actions.History);
                upd.Templates[0].Hotkey = Actions.Defaults()[Actions.History];
                upd.AddMissingHotkeys();
                Check("Einstellungen: neuer Hotkey nur, wenn er frei ist", hkNew == "Strg+Umschalt+7" && upd.Hotkeys[Actions.History].IsEmpty, hkNew);

                // 5k) Scrollaufnahme: Zusammensetzen aus einzelnen Aufnahmen
                var page = RenderPage(640, 5000);
                BitmapSource View(int y, int height = 700) => Img.Crop(page, new Int32Rect(0, y, 640, height));
                var st = new ScrollStitcher();
                var steps = new List<ScrollStep>();
                foreach (var y in new[] { 0, 0, 130, 131, 520, 900, 700, 900, 1250 }) steps.Add(st.Add(View(y)));
                Check("Scrollen: Schritte richtig erkannt",
                    steps.SequenceEqual(new[] { ScrollStep.First, ScrollStep.Same, ScrollStep.Added, ScrollStep.Added, ScrollStep.Added, ScrollStep.Added, ScrollStep.Up, ScrollStep.Same, ScrollStep.Added }), string.Join(",", steps));
                Check("Scrollen: Ergebnis pixelgleich mit der Vorlage", SamePixels(st.Build(), View(0, 1950)), $"{st.Height} px");
                Check("Scrollen: zu schnell → kein Anschluss, nichts angefügt", st.Add(View(3000)) == ScrollStep.Lost && st.Height == 1950);
                Check("Scrollen: nach dem Zurückscrollen geht es weiter", st.Add(View(1700)) == ScrollStep.Added && SamePixels(st.Build(), View(0, 2400)));

                // Halb gezeichnete Aufnahmen: ein Teil zeigt noch den alten Stand, der andere schon den neuen
                BitmapSource Torn(int above, int below) => Paste(View(below), Img.Crop(View(above), new Int32Rect(0, 0, 640, 300)), 0);
                st = new ScrollStitcher();
                foreach (var v in new[] { View(0), Torn(0, 150), View(150), View(300) }) st.Add(v);
                Check("Scrollen: halb gezeichnet (oben alt) verdoppelt nichts", SamePixels(st.Build(), View(0, 1000)), $"{st.Height} statt 1000 px");
                st = new ScrollStitcher();
                foreach (var v in new[] { View(0), Torn(150, 0), View(150), View(300) }) st.Add(v);
                Check("Scrollen: halb gezeichnet (unten alt) verdoppelt nichts", SamePixels(st.Build(), View(0, 1000)), $"{st.Height} statt 1000 px");

                st = new ScrollStitcher();
                foreach (var v in new[] { View(0), Torn(0, 150), View(150), Torn(300, 150), View(300), Torn(300, 450) }) st.Add(v);
                Check("Scrollen: letzte Aufnahme halb gezeichnet, dann bestätigt", st.Add(View(450)) == ScrollStep.Added && SamePixels(st.Build(), View(0, 1150)), $"{st.Height} statt 1150 px");

                // Feste Kopf- und Fußzeile, wandernde Bildlaufleiste
                var header = Img.Crop(RenderPage(640, 60, 900), new Int32Rect(0, 0, 640, 60));
                BitmapSource Sticky(int y) => Compose(View(y, 600), header, y);
                st = new ScrollStitcher();
                foreach (var y in new[] { 0, 210, 480, 600, 1000 }) { if (st.Add(Sticky(y)) == ScrollStep.Unsure) st.Add(Sticky(y)); }
                Check("Scrollen: bekannte Kopfzeile braucht keine neue Bestätigung", st.Add(Sticky(1210)) == ScrollStep.Added && st.Height == 1930);
                // 200 px = genau fünf Textzeilen: zufällig gleiche Zeilen kosten höchstens eine Aufnahme
                var aligned = st.Add(Sticky(1410));
                if (aligned == ScrollStep.Unsure) aligned = st.Add(Sticky(1410));
                Check("Scrollen: zufällig gleiche Zeilen halten nicht auf", aligned == ScrollStep.Added && st.Height == 2130, $"{aligned}, {st.Height} px");
                st = new ScrollStitcher();
                foreach (var y in new[] { 0, 210, 210, 480, 600, 1000 }) st.Add(Sticky(y));
                var sticky = st.Build();
                Save(sticky, Path.Combine(outDir, "scrollaufnahme.png"));
                Check("Scrollen: feste Kopf- und Fußzeile nur einmal", sticky.PixelHeight == 1720, $"{sticky.PixelHeight} statt 1720 px");
                Check("Scrollen: Inhalt zwischen Kopf und Fuß stimmt",
                    SamePixels(Img.Crop(sticky, new Int32Rect(0, 60, 600, 1600)), Img.Crop(page, new Int32Rect(0, 0, 600, 1600))));

                // 5l) Scrollaufnahme mit einem echten Fenster (scrollt sich selbst, ohne simulierte Eingaben)
                var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Visible };
                var tw = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Left = 60, Top = 60, Content = scroller, UseLayoutRounding = true };
                var tdpi = VisualTreeHelper.GetDpi(tw).DpiScaleX;
                tw.Width = 700 / tdpi; tw.Height = 500 / tdpi;
                var pageView = new Image { Source = page, Width = 640 / tdpi, Height = 5000 / tdpi, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left };
                RenderOptions.SetBitmapScalingMode(pageView, BitmapScalingMode.NearestNeighbor);
                scroller.Content = pageView;
                tw.Show();
                await Task.Delay(500);
                Toast.HideCurrent();
                var origin = pageView.PointToScreen(new Point(0, 0));
                // Bereich lässt rechts Platz für die Bildlaufleiste des Testfensters
                var panel = new ScrollPanel(new Int32Rect((int)origin.X, (int)origin.Y, 690, 490));
                var running = panel.RunAsync();
                await Task.Delay(500);
                SaveWindow(panel, Path.Combine(outDir, "scroll_bedienfeld.png"));
                for (int i = 1; i <= 8; i++) { scroller.ScrollToVerticalOffset(i * 150 / tdpi); await Task.Delay(260); }
                panel.Finish();
                var live = await running;
                tw.Close();
                Save(live, Path.Combine(outDir, "scroll_live.png"));
                Check("Scrollen: echtes Fenster, 8 Schritte zu 150 px", Math.Abs(live.PixelHeight - (490 + 1200)) <= 2, $"{live.PixelHeight} statt 1690 px");
                Check("Scrollen: Bedienfeld ist geschlossen", !panel.IsVisible);
                Check("Scrollen: Bedienfeld neben dem Bereich",
                    ScrollPanel.PlaceBeside(new Int32Rect(100, 100, 500, 500), new Int32Rect(0, 0, 1920, 1080), 360, 130) == new Point(612, 100)
                    && ScrollPanel.PlaceBeside(new Int32Rect(1500, 100, 400, 500), new Int32Rect(0, 0, 1920, 1080), 360, 130) == new Point(1128, 100)
                    && ScrollPanel.PlaceBeside(new Int32Rect(0, 0, 1920, 1080), new Int32Rect(0, 0, 1920, 1080), 360, 130) == new Point(1520, 910));

                // 5m) Lange Bilder: Abschnitte für die KI, Texterkennung in Streifen, Editor
                var pieces = Img.SplitTall(page);
                Check("Lange Bilder: Abschnitte decken alles ab", pieces.Count > 1 && pieces.Count <= 8 && pieces.Sum(p => p.PixelHeight) - 40 * (pieces.Count - 1) == 5000, $"{pieces.Count} Abschnitte");
                Check("Lange Bilder: normale Bilder bleiben ganz", Img.SplitTall(shot.Image).Count == 1 && ReferenceEquals(Img.SplitTall(sample)[0], sample));
                cfg.CheckSensitiveBeforeSend = false;
                App.Instance.SetLatest(page);
                var longReply = await App.Instance.HandleMcpRequest("latest", "");
                Check("MCP: langes Bild kommt in Abschnitten", longReply.Ok && longReply.MoreParts?.Count == pieces.Count - 1);
                cfg.CheckSensitiveBeforeSend = true;
                if (ocr)
                {
                    var secret = Paste(page, sample, 4200);
                    var found = Ocr.FindSensitive(await Ocr.RecognizeAsync(secret));
                    Check("Lange Bilder: sensible Daten weit unten gefunden", found.Any(f => f.Kind == "E-Mail" && Math.Abs(f.Box.Y - 4230) < 25) && found.Any(f => f.Kind == "API-Schlüssel"),
                        string.Join(", ", found.Select(f => $"{f.Kind}@{f.Box.Y:0}")));
                    var read = (await Ocr.RecognizeAsync(page)).Select(l => l.Text).ToList();
                    int numbers = Enumerable.Range(0, 5000 / 40).Count(n => read.Count(t => t.Contains($"{1000 + n}")) == 1);
                    Check("Lange Bilder: fast jede Zeile genau einmal gelesen", numbers >= 118, $"{numbers} von 125");
                }
                var tall = RenderPage(400, 12000);
                var tallEditor = new EditorWindow(tall) { ShowActivated = false };
                tallEditor.Show();
                await Task.Delay(300);
                tallEditor.AddRedaction(new Rect(50, 11000, 200, 100));
                var tallFlat = tallEditor.Flatten();
                Save(tallFlat, Path.Combine(outDir, "editor_lang.png"));
                Check("Lange Bilder: Schwärzen im Editor an der richtigen Stelle", tallFlat.PixelHeight == 12000 && PixelAt(tallFlat, 150, 11050).R < 10 && PixelAt(tallFlat, 150, 10995) == PixelAt(tall, 150, 10995));
                int off = MaxDifference(Img.Crop(tallFlat, new Int32Rect(0, 0, 400, 10900)), Img.Crop(tall, new Int32Rect(0, 0, 400, 10900)));
                Check("Lange Bilder: Rest bleibt pixelgleich", off == 0, $"größte Abweichung {off} von 255");
                tallEditor.Close();

                // 5n) Anheften
                var pin = new PinWindow(sample, new Int32Rect(120, 140, sample.PixelWidth, sample.PixelHeight)) { ShowActivated = false };
                pin.Show();
                await Task.Delay(300);
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(pin).Handle, out var pr);
                var pdpi = VisualTreeHelper.GetDpi(pin).DpiScaleX;
                Check("Anheften: Originalgröße an der Stelle der Aufnahme", Math.Abs(pr.Left + pdpi - 120) <= 2 && Math.Abs(pr.Top + pdpi - 140) <= 2 && Math.Abs(pr.Right - pr.Left - 760 - 2 * pdpi) <= 3,
                    $"{pr.Left},{pr.Top} {pr.Right - pr.Left}×{pr.Bottom - pr.Top}");
                SaveWindow(pin, Path.Combine(outDir, "angeheftet.png"));
                pin.ZoomBy(0.5);
                Check("Anheften: Größe ändern", Math.Abs(pin.ZoomFactor - 0.5) < 0.001);
                Check("Anheften: zu große Bilder passen auf den Monitor", PinWindow.FitFactor(800, 12000, 1920, 1080) * 12000 <= 1080 && PinWindow.FitFactor(800, 600, 1920, 1080) == 1);
                PinWindow.CloseAll();
                Check("Anheften: alle schließen", !App.Current.Windows.OfType<PinWindow>().Any());

                // 5o) Kaputte Einstellungsdatei und Fehlerprotokoll (in einem eigenen Ordner)
                var setFile = Path.Combine(outDir, "settings.json");
                foreach (var f in Directory.GetFiles(outDir, "settings.*")) File.Delete(f);
                new AppSettings { DelaySeconds = 5 }.Save(setFile);
                Check("Einstellungen: speichern und laden", AppSettings.Load(setFile).DelaySeconds == 5 && AppSettings.BrokenFile == null && !File.Exists(setFile + ".neu"));
                File.WriteAllText(setFile, "{ \"DelaySeconds\": 5, kaputt");
                var fallback = AppSettings.Load(setFile);
                Check("Einstellungen: kaputte Datei wird aufgehoben", fallback.DelaySeconds == 3 && AppSettings.BrokenFile != null && File.ReadAllText(AppSettings.BrokenFile).Contains("kaputt"));
                Check("Fehlerprotokoll: Eintrag geschrieben", File.Exists(Log.FilePath) && File.ReadAllText(Log.FilePath).Contains("Einstellungen lesen"));
                Lang.Set(Lang.De);

                // 5p–5t) Herausschneiden, Dateien, Herausziehen, QR-Codes
                await TestExport(outDir, sample, ocr, (name, ok, detail) => Check(name, ok, detail));
                await TestSteps(outDir, sample, ocr, (name, ok, detail) => Check(name, ok, detail), Skip);

                // 5z) Einstellungen mit störenden Hotkeys, wie nach einem Update von 0.1
                var beforeClash = App.Instance.Settings;
                var clash = beforeClash.Clone();
                clash.Hotkeys = Actions.Defaults();
                clash.Hotkeys[Actions.Region] = Hk(Native.MOD_CONTROL, 'A');
                clash.Hotkeys[Actions.Claude] = Hk(cs, 'C');
                clash.Hotkeys[Actions.Ocr] = Hk(cs, 'T');
                clash.Hotkeys[Actions.Delayed] = Hk(cs, 'D');
                App.Instance.Settings = clash;
                var clashWin = new SettingsWindow { ShowActivated = false };
                clashWin.Show();
                var replaceButton = (FrameworkElement)clashWin.FindName("BtnReplaceClashing");
                bool offered = replaceButton.Visibility == Visibility.Visible;
                replaceButton.BringIntoView();
                await Task.Delay(400);
                SaveWindow(clashWin, Path.Combine(outDir, "einstellungen_kollision.png"));
                clashWin.ReplaceClashing(_ => true);
                await Task.Delay(200);
                SaveWindow(clashWin, Path.Combine(outDir, "einstellungen_ersetzt.png"));
                Check("Einstellungen: störende Hotkeys mit einem Klick ersetzt", offered && replaceButton.Visibility != Visibility.Visible && Texts(clashWin).Any(t => t.StartsWith("4 Hotkeys ersetzt")));
                clashWin.Close();
                App.Instance.Settings = beforeClash;

                // 6) Einstellungen
                var settings = new SettingsWindow { ShowActivated = false };
                settings.Show();
                await Task.Delay(800);
                SaveWindow(settings, Path.Combine(outDir, "einstellungen.png"));
                if (settings.FindName("FileNameExample") is FrameworkElement example)
                {
                    example.BringIntoView();
                    await Task.Delay(200);
                    SaveWindow(settings, Path.Combine(outDir, "einstellungen_speichern.png"));
                }
                if (settings.FindName("BtnUpdate") is FrameworkElement updateButton)
                {
                    updateButton.BringIntoView(new Rect(0, -160, 10, 320));
                    await Task.Delay(300);
                    SaveWindow(settings, Path.Combine(outDir, "einstellungen_system.png"));
                }
                if (settings.FindName("AiTargetPanel") is FrameworkElement aiPanel)
                {
                    ((System.Windows.Controls.TextBox)settings.FindName("TxtTerms")).Text = "Muster GmbH\r\nSeeadler";
                    aiPanel.BringIntoView(new Rect(0, -40, 10, 400));
                    await Task.Delay(400);
                    SaveWindow(settings, Path.Combine(outDir, "einstellungen_ki.png"));
                }
                foreach (var name in new[] { "ChkSensitive", "ChkRestore", "ChkMcp", "ChkMcpHistory", "ChkAutostart", "ChkStartMenu", "ChkUpdates" })
                {
                    var chk = (FrameworkElement)settings.FindName(name);
                    var parent = (FrameworkElement)chk.Parent;
                    double y = chk.ActualHeight / 2;
                    bool Hits(Point p) => parent.InputHitTest(p) is System.Windows.Media.Visual v && (v == chk || chk.IsAncestorOf(v));
                    var onBox = chk.TranslatePoint(new Point(8, y), parent);
                    var onText = chk.TranslatePoint(new Point(chk.ActualWidth - 6, y), parent);
                    var empty = new Point(onText.X + 16, onText.Y);
                    var edge = new Point(parent.ActualWidth - 5, onText.Y);
                    Check($"Klickfläche {name}: nur Kästchen und Text", Hits(onBox) && Hits(onText) && !Hits(empty) && !Hits(edge),
                        $"{chk.ActualWidth:0} von {parent.ActualWidth:0} px breit");
                }
                settings.Close();

                // 7) Toast
                var toast = Toast.Show("An Claude gesendet", "Bild und Text stehen im Eingabefeld. Mit Eingabe abschicken.", ToastKind.Success, 0);
                await Task.Delay(400);
                SaveWindow(toast, Path.Combine(outDir, "toast.png"));
                int clicks = 0;
                void Click(Toast t) => t.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                toast.Update("Text kopiert", "Beispiel", ToastKind.Success, () => clicks++);
                toast = Toast.Show("Andere Meldung", "ohne Aktion", ToastKind.Info, 0);
                Click(toast);
                Check("Meldung: neue Meldung erbt keine Klick-Aktion", clicks == 0 && !toast.IsVisible);
                toast = Toast.Show("Text kopiert", "Beispiel", ToastKind.Success, 0);
                toast.Update("Text kopiert", "Beispiel", ToastKind.Success, () => clicks++);
                Click(toast);
                Check("Meldung: Klick führt die Aktion einmal aus und schließt", clicks == 1 && !toast.IsVisible);

                // 9) Englische Oberfläche mit frischen Einstellungen (nur im Speicher)
                Lang.Set(Lang.En);
                App.Instance.Settings = new AppSettings { Language = Lang.En };
                var hkEn = App.Instance.Settings.Hotkeys[Actions.Region].ToString();
                Check("Sprache: Hotkeys englisch", hkEn == "Ctrl+Shift+1", hkEn);
                Check("Sprache: Windows auf Deutsch → Deutsch, sonst Englisch",
                    Lang.IsGerman(new System.Globalization.CultureInfo("de-AT")) && !Lang.IsGerman(new System.Globalization.CultureInfo("fr-FR")) && Lang.Resolve(Lang.En) && !Lang.Resolve(Lang.De));
                void CheckEnglish(string what, IEnumerable<string> texts)
                {
                    var all = texts.Distinct().Where(t => t != "Deutsch" && t != "// Sprache / Language").ToList();
                    var german = all.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"[äöüÄÖÜß„]|\b(der|die|das|und|oder|mit|ohne|nicht|wird|Bereich|Fenster|Speichern|Strg|Umschalt|Vorlage|frei|An|kopieren|Ordner)\b")).ToList();
                    Check($"Sprache: {what} vollständig englisch", all.Count > 5 && german.Count == 0, german.Count == 0 ? $"{all.Count} Texte" : string.Join(" | ", german));
                }
                var settingsEn = new SettingsWindow { ShowActivated = false };
                settingsEn.Show();
                await Task.Delay(500);
                SaveWindow(settingsEn, Path.Combine(outDir, "einstellungen_en.png"));
                CheckEnglish("Einstellungen", Texts(settingsEn));
                settingsEn.Close();
                var editorEn = new EditorWindow(sample, hits, -1) { ShowActivated = false };
                editorEn.Show();
                await Task.Delay(500);
                SaveWindow(editorEn, Path.Combine(outDir, "editor_en.png"));
                CheckEnglish("Editor", Texts(editorEn));
                editorEn.Close();
                var welcomeEn = new WelcomeWindow(Array.Empty<string>()) { ShowActivated = false };
                welcomeEn.Show();
                await Task.Delay(400);
                SaveWindow(welcomeEn, Path.Combine(outDir, "willkommen_en.png"));
                CheckEnglish("Willkommen", Texts(welcomeEn));
                welcomeEn.Close();
                var historyEn = new HistoryWindow { ShowActivated = false };
                historyEn.Show();
                await Task.Delay(300);
                CheckEnglish("Verlauf", Texts(historyEn));
                historyEn.Close();
                var guideEn = new GuideWindow(new[] { new GuideStep { Png = Img.Encode(sample, "png"), Click = new Point(50, 50), Text = new ClickTarget("Paint", "Save").Sentence(false, false) } }) { ShowActivated = false };
                guideEn.Show();
                await guideEn.ThumbsReady;
                await Task.Delay(300);
                SaveWindow(guideEn, Path.Combine(outDir, "anleitung_en.png"));
                CheckEnglish("Anleitung", Texts(guideEn).Append(guideEn.Steps[0].Text).Append(((TextBox)guideEn.FindName("TitleBox")).Text).Append(Guide.ToPrompt("x", new[] { guideEn.Steps[0].Step }, null)));
                guideEn.Close();
                var panelEn = new StepPanel(new StepRecorder());
                CheckEnglish("Schritt-Rekorder", Texts(panelEn).Concat(Texts((DependencyObject)panelEn.Content)));
                panelEn.Close();
                var textEn = new TextWindow("Password: hunter2x", new List<SensitiveHit>(), "| a | b |\r\n| --- | --- |\r\n| c | d |") { ShowActivated = false };
                textEn.Show();
                textEn.CheckBeforeSend(-1);
                await Task.Delay(300);
                SaveWindow(textEn, Path.Combine(outDir, "text_en.png"));
                CheckEnglish("Textfenster", Texts(textEn));
                textEn.ShowTable();
                textEn.ShowGrid(true);
                await Task.Delay(100);
                CheckEnglish("Zellenansicht", Texts(textEn));
                textEn.Box.Undo();
                Check("Sprache: Platzhalter englisch", textEn.ReplaceSensitive() == 1 && textEn.Text == "Password: [credentials]", textEn.Text);
                textEn.Close();
                CheckEnglish("Aktionen im Tray-Menü", Actions.All.Select(a => a.Label));

                var tpl = new AppSettings();
                tpl.Templates[1].Text = "My own text";
                tpl.TranslateTemplates(toEnglish: false);
                Check("Sprache: Vorlagen wechseln mit, eigene Texte bleiben",
                    tpl.Templates[0].Name == "Fehler erklären" && tpl.Templates[1].Name == "Text übersetzen" && tpl.Templates[1].Text == "My own text");
                Lang.Set(Lang.De);

                // 8) Claude-Fenster
                var claude = ClaudeSender.FindClaudeWindow();
                log.AppendLine($"INFO  Claude-Fenster gefunden: {(claude != IntPtr.Zero ? "ja" : "nein")}");
            }
            catch (Exception ex)
            {
                fails++;
                log.AppendLine("FAIL  Ausnahme: " + ex);
            }

            log.AppendLine($"== {fails} Fehler ==");
            File.WriteAllText(Path.Combine(outDir, "bericht.txt"), log.ToString(), Encoding.UTF8);
            return fails;
        }

        private static async Task TestExport(string outDir, BitmapSource sample, bool ocr, Action<string, bool, string> report)
        {
            void Check(string name, bool ok, string detail = "") => report(name, ok, detail);

            // 5p) Streifen herausschneiden
            var cut = new EditorWindow(sample) { ShowActivated = false };
            cut.Show();
            await Task.Delay(300);
            cut.Draw("cut", true, new Point(300, 70), new Point(320, 110)); // eher nach unten = Zeilen
            var shorter = cut.Flatten();
            Check("Herausschneiden: Zeilen über die ganze Breite", shorter.PixelWidth == 760 && shorter.PixelHeight == 240
                && SamePixels(Img.Crop(shorter, new Int32Rect(0, 0, 760, 70)), Img.Crop(sample, new Int32Rect(0, 0, 760, 70)))
                && SamePixels(Img.Crop(shorter, new Int32Rect(0, 70, 760, 170)), Img.Crop(sample, new Int32Rect(0, 110, 760, 170))), $"{shorter.PixelWidth}×{shorter.PixelHeight}");
            cut.Undo();
            Check("Herausschneiden: Rückgängig", SamePixels(cut.Flatten(), sample));
            cut.Draw("cut", false, new Point(600, 100), new Point(500, 130)); // auch rückwärts gezogen
            var narrower = cut.Flatten();
            Check("Herausschneiden: Spalten mit sichtbarer Schnittlinie", narrower.PixelWidth == 660 && narrower.PixelHeight == 280
                && PixelAt(narrower, 500, 2) == Color.FromRgb(0x80, 0x80, 0x80) && PixelAt(narrower, 499, 2) == Color.FromRgb(0x80, 0x80, 0x80) && PixelAt(narrower, 500, 7) == Colors.White
                && SamePixels(Img.Crop(narrower, new Int32Rect(501, 0, 159, 280)), Img.Crop(sample, new Int32Rect(601, 0, 159, 280))));
            SaveWindow(cut, Path.Combine(outDir, "editor_herausschneiden.png"));
            cut.Undo();
            cut.Draw("cut", false, new Point(300, 0), new Point(300, 280));
            Check("Herausschneiden: nie das ganze Bild", SamePixels(cut.Flatten(), sample));
            cut.AddRedaction(new Rect(30, 30, 200, 30));
            cut.Draw("cut", false, new Point(10, 200), new Point(12, 280));
            Check("Herausschneiden: am Rand ohne Linie, Schwärzungen bleiben", cut.Flatten().PixelHeight == 200 && PixelAt(cut.Flatten(), 100, 40) == Colors.Black && PixelAt(cut.Flatten(), 2, 199) == Colors.White);
            cut.Close();

            // 5q) WebP und PDF
            // WPF zeichnet Schriftkanten teils mit 254 statt 255 Deckkraft; für den genauen Vergleich ganz deckend
            var solid = Img.Pixels(sample);
            int faint = Enumerable.Range(0, solid.Length / 4).Count(i => solid[i * 4 + 3] != 255);
            for (int i = 3; i < solid.Length; i += 4) solid[i] = 255;
            sample = FromBgra(760, 280, solid);
            var webp = Img.Encode(sample, "webp");
            using (var decoded = SkiaSharp.SKBitmap.Decode(webp))
            {
                int png = Img.Encode(sample, "png").Length;
                var back = new byte[sample.PixelWidth * sample.PixelHeight * 4];
                using (var pixels = decoded.Copy(SkiaSharp.SKColorType.Bgra8888)) System.Runtime.InteropServices.Marshal.Copy(pixels.GetPixels(), back, 0, back.Length);
                var original = Img.Pixels(sample);
                Check("WebP: verlustfrei", decoded.Width == 760 && decoded.Height == 280 && back.SequenceEqual(original), $"{decoded.Width}×{decoded.Height}, {back.Zip(original).Count(p => p.First != p.Second)} Bytes anders, höchstens um {back.Zip(original).Max(p => Math.Abs(p.First - p.Second))}, {Encoding.ASCII.GetString(webp, 12, 4)}");
                Check("WebP: kleiner als PNG", webp.Length < png, $"{webp.Length} statt {png} Bytes, {faint} Pixel im Testbild nicht ganz deckend");
            }
            bool refused = false;
            try { Img.Encode(FromBgra(1, 16384, new byte[16384 * 4]), "webp"); } catch (InvalidOperationException) { refused = true; }
            Check("WebP: zu große Bilder werden abgelehnt, nicht beschädigt", refused);
            var pdf = Img.Encode(sample, "pdf");
            File.WriteAllBytes(Path.Combine(outDir, "bild.pdf"), pdf);
            var raw = Encoding.Latin1.GetString(pdf);
            // Das Verzeichnis am Ende muss auf die fünf Objekte zeigen, sonst halten manche Programme die Datei für beschädigt
            var starts = System.Text.RegularExpressions.Regex.Matches(raw, @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value)).ToList();
            int table = int.Parse(System.Text.RegularExpressions.Regex.Match(raw, @"startxref\n(\d+)\n%%EOF\n$").Groups[1].Value);
            Check("PDF: Aufbau und Seitengröße", raw.StartsWith("%PDF-1.4\n") && starts.Count == 5 && starts.Select((from, i) => raw[from..].StartsWith($"{i + 1} 0 obj\n")).All(x => x)
                && raw[table..].StartsWith("xref\n") && raw.Contains("/MediaBox [0 0 570 210]"));
            int begin = raw.IndexOf("stream\n", raw.IndexOf("/Subtype /Image")) + 7;
            using (var zip = new System.IO.Compression.ZLibStream(new MemoryStream(pdf, begin, pdf.Length - begin), System.IO.Compression.CompressionMode.Decompress))
            {
                var original = Img.Pixels(sample);
                byte[] line = new byte[760 * 3 + 1], row = new byte[760 * 3];
                bool same = true;
                for (int y = 0; y < 280; y++)
                {
                    zip.ReadExactly(line);
                    for (int i = 0; i < row.Length; i++)
                    {
                        row[i] += line[i + 1];
                        same &= row[i] == original[(y * 760 + i / 3) * 4 + 2 - i % 3];
                    }
                }
                Check("PDF: Bild ist verlustfrei enthalten", same, $"{pdf.Length} Bytes");
            }
            Check("Format: nach der Dateiendung", ImageFiles.FromPath("a.JPEG") == "jpg" && ImageFiles.FromPath("a.WebP") == "webp" && ImageFiles.FromPath("a.pdf") == "pdf" && ImageFiles.FromPath("a.bmp") == "png" && ImageFiles.Clean(null) == "png");

            // 5r) Eigene Dateinamen
            var at = new DateTime(2026, 12, 30, 9, 5, 7);
            Check("Dateiname: Vorgabe wie bisher", FileNames.Build("", at, "png") == "Glut_2026-12-30_09-05-07.png" && FileNames.Build("Glut_{date}_{time}", at, "jpg") == "Glut_2026-12-30_09-05-07.jpg");
            Check("Dateiname: eigene Vorlage mit Nummer", FileNames.Build("Kunde {DATUM} {nr}", at, "webp", n => n.Contains("001") || n.Contains("002")) == "Kunde 2026-12-30 003.webp");
            Check("Dateiname: verbotene Zeichen und Ordner", FileNames.Build(@"..\a/b:c?{zeit}. ", at, "png") == "..-a-b-c-09-05-07.png" && FileNames.Build("con", at, "png") == "_con.png" && FileNames.Build("...", at, "png") == "Glut.png" && FileNames.Build(new string('x', 500), at, "png").Length == 124,
                FileNames.Build(@"..\a/b:c?{zeit}. ", at, "png"));
            Check("Dateiname: Vorgabe wird nicht festgeschrieben", FileNames.ToSetting(" Glut_{datum}_{zeit} ") == "" && FileNames.ToSetting("Glut_{date}_{time}") == "" && FileNames.ToSetting("x{nr}") == "x{nr}");

            // 5s) Herausziehen: die Datei, die andere Programme bekommen (ohne echtes Ziehen)
            var dragSettings = new AppSettings { SaveFolder = outDir, FileNamePattern = "Zug", Format = "webp" };
            var (dragFolder, dragged) = DragOut.Write(new[] { (sample, at), (shorter, at) }, dragSettings);
            Check("Herausziehen: eigene Namen und eingestelltes Format", dragged.Select(Path.GetFileName).SequenceEqual(new[] { "Zug.webp", "Zug_2.webp" }) && dragged.All(File.Exists) && File.ReadAllBytes(dragged[0]).SequenceEqual(webp));
            Check("Herausziehen: wird als Dateien übergeben", DragOut.Data(dragged).GetFileDropList().Cast<string>().SequenceEqual(dragged));
            DragOut.DeleteLeftovers();
            bool keptFresh = Directory.Exists(dragFolder);
            Directory.SetCreationTimeUtc(dragFolder, DateTime.UtcNow.AddHours(-1));
            DragOut.DeleteLeftovers();
            Check("Herausziehen: Dateien verschwinden wieder", keptFresh && !Directory.Exists(dragFolder));

            // 5s2) „Ziehen“ anklicken: Das Bild ist zum Greifen bereit
            var grab = new EditorWindow(sample) { ShowActivated = false };
            grab.Show();
            await Task.Delay(300);
            var badge = (FrameworkElement)grab.FindName("DragBadge");
            var board = (FrameworkElement)grab.FindName("Board");
            grab.SelectTool("rect");
            bool hiddenBefore = !badge.IsVisible;
            string Place() { var o = board.PointToScreen(new Point(0, 0)); var u = board.PointToScreen(new Point(760, 280)); return $"{o.X - grab.PointToScreen(new Point(0, 0)).X:0},{o.Y - grab.PointToScreen(new Point(0, 0)).Y:0} {u.X - o.X:0}×{u.Y - o.Y:0}"; }
            var placeBefore = Place();
            grab.OnDragOutClick(grab, new RoutedEventArgs());
            await Task.Delay(100);
            Check("Ziehen: nach dem Klick bereit, mit Symbol und Hand", hiddenBefore && grab.DragReady && badge.IsVisible && board.Cursor == System.Windows.Input.Cursors.Hand);
            var shownPixels = board.PointToScreen(new Point(760, 0)).X - board.PointToScreen(new Point(0, 0)).X;
            Check("Editor: Bild ist nach dem Öffnen in Originalgröße zu sehen", Math.Abs(shownPixels - 760) < 2, $"{shownPixels:0} statt 760 Pixel");
            Check("Ziehen: Bild behält Größe und Platz", Place() == placeBefore, $"vorher {placeBefore}, nachher {Place()}, Skalierung {VisualTreeHelper.GetDpi(grab).DpiScaleX}");
            Check("Ziehen: Symbol gehört nicht zum Bild und fängt keine Klicks ab", SamePixels(grab.Flatten(), sample) && !badge.IsHitTestVisible);
            SaveWindow(grab, Path.Combine(outDir, "editor_ziehen.png"));
            board.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            board.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
            Check("Ziehen: Klick aufs Bild zeichnet nichts", grab.DragReady && SamePixels(grab.Flatten(), sample));
            grab.OnDragOutClick(grab, new RoutedEventArgs());
            await Task.Delay(50);
            Check("Ziehen: zweiter Klick schaltet aus, voriges Werkzeug kommt zurück", !grab.DragReady && !badge.IsVisible && ((System.Windows.Controls.Panel)grab.FindName("ToolPanel")).Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().Single(b => b.IsChecked == true).Tag.Equals("rect"));
            grab.Close();
            var carried = new DragPreview(sample, 3);
            carried.Show();
            await Task.Delay(100);
            Native.GetCursorPos(out var mouse);
            carried.Follow();
            var corner = carried.PointToScreen(new Point(0, 0));
            Check("Ziehen: kleines Bild läuft neben der Maus mit", Math.Abs(corner.X - mouse.X - 18) < 60 && Math.Abs(corner.Y - mouse.Y - 18) < 60 && carried.ActualWidth <= 184 && carried.ActualHeight <= 124, $"{carried.ActualWidth:0}×{carried.ActualHeight:0}");
            carried.Close();

            // 5t) QR-Codes
            const string link = "https://example.com/glut?id=42", wifi = "WIFI:T:WPA;S:Büro;P:geheim;;";
            var withCodes = PasteAt(PasteAt(FromBgra(900, 520, Enumerable.Repeat((byte)255, 900 * 520 * 4).ToArray()), sample, 0, 0), RenderQr(link, 5), 60, 300);
            withCodes = PasteAt(withCodes, RenderQr(wifi, 4), 600, 310);
            Save(withCodes, Path.Combine(outDir, "qr.png"));
            var codes = await QrReader.ReadAsync(withCodes);
            Check("QR: zwei Codes samt Umlaut", codes.Select(c => c.Text).OrderBy(t => t).SequenceEqual(new[] { wifi, link }.OrderBy(t => t)), string.Join(" | ", codes.Select(c => c.Text)));
            var inverted = Img.Pixels(withCodes);
            for (int i = 0; i < inverted.Length; i++) if (i % 4 != 3) inverted[i] = (byte)(255 - inverted[i]);
            Check("QR: hell auf dunkel", (await QrReader.ReadAsync(FromBgra(900, 520, inverted))).Count == 2);
            Check("QR: nichts erfunden", (await QrReader.ReadAsync(sample)).Count == 0 && (await QrReader.ReadAsync(FromBgra(1, 1, new byte[4]))).Count == 0);
            var big = PasteAt(FromBgra(3840, 2160, Enumerable.Repeat((byte)240, 3840 * 2160 * 4).ToArray()), RenderQr(link, 3), 3000, 1700);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var inBig = await QrReader.ReadAsync(big);
            Check("QR: kleiner Code auf einem 4K-Bildschirm, unter 4 Sekunden", inBig.Count == 1 && inBig[0].Text == link && clock.ElapsedMilliseconds < 4000, $"{inBig.Count} Codes, {clock.ElapsedMilliseconds} ms");
            if (ocr)
            {
                var readCodes = await RecognizedText.ReadAsync(withCodes);
                Check("QR: Inhalt steht unter dem Text", readCodes.Codes == 2 && readCodes.Text.Contains("Normaler Text") && readCodes.Text.Contains("QR-Code: " + link) && readCodes.Text.IndexOf("Normaler Text") < readCodes.Text.IndexOf(link), Flat(readCodes.Text));
                Check("QR: einzelner Code ohne Zusatz", (await RecognizedText.ReadAsync(RenderQr(link, 6))).Text == link);
            }
        }

        /// <summary>5u) Schritt-Rekorder. Klicks werden nachgestellt, es bewegt sich keine echte Maus.</summary>
        private static async Task TestSteps(string outDir, BitmapSource sample, bool ocr, Action<string, bool, string> report, Action<string, string> skip)
        {
            void Check(string name, bool ok, string detail = "") => report(name, ok, detail);

            Check("Schritte: Beschreibung nach Art des Klicks",
                new ClickTarget("Paint", "Datei").Sentence(false, false) == "Klick auf „Datei“ (Paint)" && new ClickTarget("Paint", "Bild").Sentence(true, false) == "Rechtsklick auf „Bild“ (Paint)"
                && new ClickTarget("Paint").Sentence(false, true) == "Doppelklick in Paint" && new ClickTarget("Paint", "Name", true).Sentence(false, false) == "Klick in das Feld „Name“ (Paint)"
                && new ClickTarget("").Sentence(false, false) == "Klick auf die markierte Stelle");
            Check("Schritte: lange und mehrzeilige Namen werden gekürzt", ClickTarget.Clean("a\r\n  b\u200E") == "a b" && ClickTarget.Clean(new string('x', 500)).Length == 60 && ClickTarget.Clean(null) == "");
            var monitor = new Int32Rect(-1920, 0, 1920, 1080);
            Check("Schritte: Ausschnitt bleibt auf dem Monitor", StepRecorder.Within(new Int32Rect(-2000, -10, 900, 500), monitor, -1500, 20).Equals(new Int32Rect(-1920, 0, 820, 490))
                && StepRecorder.Within(new Int32Rect(-900, 0, 100, 100), monitor, -1500, 20).Equals(monitor));
            Check("Schritte: Terminal darf den Rekorder nicht starten", !AppCommands.IsAllowed(Actions.Steps));
            using (var watcher = new ClickWatcher(_ => { }))
                Check("Schritte: Windows meldet Klicks an Glut", watcher.IsActive);

            // Aufnahme an einem eigenen Testfenster
            var name = new TextBox { Text = "geheimer Inhalt", Height = 40, Margin = new Thickness(0, 0, 0, 20) };
            System.Windows.Automation.AutomationProperties.SetName(name, "Kundenname");
            var save = new Button { Content = "Testknopf", Height = 60 };
            var body = new StackPanel { Margin = new Thickness(40) };
            body.Children.Add(name);
            body.Children.Add(save);
            var target = new Window { Title = "Testfenster", Width = 620, Height = 420, Left = 60, Top = 60, Topmost = true, ShowActivated = false, ShowInTaskbar = false, Background = Brushes.White, Content = body };
            target.Show();
            await Task.Delay(500);
            var hwnd = new System.Windows.Interop.WindowInteropHelper(target).Handle;
            ClickInfo At(FrameworkElement el, uint time, bool right = false)
            {
                var p = el.PointToScreen(new Point(el.ActualWidth / 2, el.ActualHeight / 2));
                return new ClickInfo((int)p.X, (int)p.Y, right, time);
            }
            bool Visible(ClickInfo c) => Native.GetAncestor(Native.WindowFromPoint(new Native.POINT { X = c.X, Y = c.Y }), Native.GA_ROOT) == hwnd;
            if (!Visible(At(save, 0)) || !Visible(At(name, 0))) skip("Schritte: Aufnahme", "das Testfenster ist verdeckt");
            else
            {
                using var own = new StepRecorder();
                var first = At(save, 1000);
                await Task.Run(() => own.OnClick(first));
                Check("Schritte: Klicks auf Glut selbst zählen nicht", (await own.StopAsync()).Count == 0);

                using var rec = new StepRecorder(includeOwn: true);
                int changes = 0;
                rec.Changed += () => changes++;
                var clicks = new[] { At(save, 10_000), At(name, 20_000), At(save, 30_000, right: true), At(name, 40_000), At(name, 40_100) };
                long slowest = 0;
                foreach (var c in clicks)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    await Task.Run(() => { clock.Restart(); rec.OnClick(c); clock.Stop(); });
                    slowest = Math.Max(slowest, clock.ElapsedMilliseconds);
                    await Task.Delay(100);
                }
                rec.Paused = true;
                var paused = At(save, 50_000);
                await Task.Run(() => rec.OnClick(paused));
                var steps = await rec.StopAsync();
                Check("Schritte: vier Schritte, Doppelklick zählt einmal, Pause gar nicht", steps.Count == 4 && changes >= 5, $"{steps.Count} Schritte");
                Check("Schritte: Name des Knopfs und des Felds, nie der Inhalt",
                    steps.Count == 4 && steps[0].Text.StartsWith("Klick auf „Testknopf“") && steps[1].Text.StartsWith("Klick in das Feld „Kundenname“") && steps[2].Text.StartsWith("Rechtsklick auf „Testknopf“") && steps[3].Text.StartsWith("Doppelklick in das Feld")
                    && steps.All(s => !s.Text.Contains("geheim")), string.Join(" | ", steps.Select(s => s.Text)));
                Check("Schritte: Programm für den Titel gemerkt", steps.All(s => s.App.Length > 0), string.Join(" | ", steps.Select(s => s.App)));
                Check("Schritte: ein Klick wartet nur kurz", slowest < 400, $"höchstens {slowest} ms");
                var bounds = ScreenCapture.WindowBounds(hwnd).Value;
                var image = steps[0].Load();
                Check("Schritte: Bild zeigt genau das Fenster, Klickstelle passt", image.PixelWidth == bounds.Width && image.PixelHeight == bounds.Height
                    && steps[0].Click == new Point(clicks[0].X - bounds.X, clicks[0].Y - bounds.Y), $"{image.PixelWidth}×{image.PixelHeight}, Fenster {bounds.Width}×{bounds.Height}");
                rec.RemoveLast();
                Check("Schritte: letzten löschen", rec.Steps.Count == 3);
                File.WriteAllBytes(Path.Combine(outDir, "schritt.png"), steps[0].MarkedPng());
            }
            target.Close();

            // Bedienfeld
            var recorder = new StepRecorder();
            var panel = new StepPanel(recorder);
            var running = panel.RunAsync();
            await Task.Delay(300);
            var panelTexts = string.Join(" ", Texts(panel));
            panel.TogglePause();
            Check("Schritte: Bedienfeld zeigt Aufnahme und Pause", panelTexts.Contains("Nimmt auf: 0 Schritte") && recorder.Paused && string.Join(" ", Texts(panel)).Contains("Pause: 0 Schritte"), panelTexts);
            SaveWindow(panel, Path.Combine(outDir, "schritt_rekorder.png"));
            panel.Finish();
            Check("Schritte: „Fertig“ beendet die Aufnahme", (await running)?.Count == 0 && !panel.IsVisible);

            // Anleitung bearbeiten
            var png = Img.Encode(sample, "png");
            var plain = Img.Encode(Img.Crop(sample, new Int32Rect(0, 200, 760, 80)), "png"); // ohne sensible Daten
            GuideStep Step(int i, byte[] img) => new() { Png = img, Click = new Point(400, 40), Text = $"Klick auf „Knopf {i}“ <b>" };
            var marked = GuideStep.Decode(Step(1, plain).MarkedPng());
            Check("Anleitung: Klickstelle eingekreist, Rest unverändert", PixelAt(marked, 384, 40) != Colors.White && PixelAt(marked, 400, 40) == PixelAt(GuideStep.Decode(plain), 400, 40) && marked.PixelWidth == 760
                && SamePixels(Img.Crop(marked, new Int32Rect(0, 0, 330, 80)), Img.Crop(GuideStep.Decode(plain), new Int32Rect(0, 0, 330, 80))));
            bool clicksWas = App.Instance.Settings.GuideShowClicks; // nicht von der Wahl des Nutzers abhängen
            App.Instance.Settings.GuideShowClicks = false;
            var hidden = new GuideWindow(new[] { Step(1, plain) }) { ShowActivated = false };
            Check("Anleitung: gemerkte Wahl „Klicks ausblenden“ gilt für neue Aufnahmen", !hidden.Steps[0].Step.IsMarked && hidden.Steps[0].HasClick);
            hidden.Close();
            App.Instance.Settings.GuideShowClicks = true;
            var guide = new GuideWindow(Enumerable.Range(1, 3).Select(i => Step(i, plain))) { ShowActivated = false };
            App.Instance.Settings.GuideShowClicks = clicksWas;
            guide.Show();
            await guide.ThumbsReady;
            await Task.Delay(200);
            SaveWindow(guide, Path.Combine(outDir, "anleitung.png"));
            guide.Move(guide.Steps[2], -1);
            guide.Move(guide.Steps[0], -1); // schon oben
            var order = string.Concat(guide.Steps.Select(s => s.Text[17]));
            guide.Delete(guide.Steps[0]);
            bool renumbered = guide.Steps.Count == 2 && guide.Steps[0].Number == 1 && !guide.Steps[0].CanUp && !guide.Steps[1].CanDown;
            guide.Restore();
            Check("Anleitung: verschieben, löschen, zurückholen", order == "132" && renumbered && string.Concat(guide.Steps.Select(s => s.Text[17])) == "132", order);

            bool IsPlain(GuideStep s) => SamePixels(GuideStep.Decode(s.MarkedPng()), s.Load());
            guide.ShowClicks(false, new[] { guide.Steps[1] });
            bool one = IsPlain(guide.Steps[1].Step) && !IsPlain(guide.Steps[0].Step) && guide.Steps[1].ClickLabel == "Klick zeigen" && (string)((Button)guide.FindName("BtnClicks")).Content == "Klicks ausblenden";
            guide.ShowClicks(false, guide.Steps);
            await guide.ThumbsReady;
            await Task.Delay(100);
            SaveWindow(guide, Path.Combine(outDir, "anleitung_ohne_klicks.png"));
            Check("Anleitung: Klicks ausblenden, einzeln und alle", one && guide.Steps.All(v => IsPlain(v.Step)) && (string)((Button)guide.FindName("BtnClicks")).Content == "Klicks zeigen"
                && !Guide.ToPrompt("T", guide.Steps.Select(v => v.Step).ToList(), null).Contains("Kreis"));
            guide.ShowClicks(true, guide.Steps);
            Check("Anleitung: Klicks wieder zeigen", guide.Steps.All(v => !IsPlain(v.Step)) && Guide.ToPrompt("T", guide.Steps.Select(v => v.Step).ToList(), null).Contains("Kreis"));

            // Die Klickstelle wandert beim Bearbeiten mit
            Point? moved = null;
            var tracker = new EditorWindow(GuideStep.Decode(png), click: new Point(400, 100), apply: (_, p) => moved = p) { ShowActivated = false };
            tracker.Show();
            tracker.CropTo(new Int32Rect(100, 20, 600, 240));
            tracker.Draw("cut", true, new Point(300, 10), new Point(300, 50));
            tracker.ScaleToWidth(300);
            tracker.Apply();
            Check("Anleitung: Klickstelle stimmt nach Zuschneiden, Herausschneiden, Verkleinern", moved is { } m && Math.Abs(m.X - 150) <= 1 && Math.Abs(m.Y - 20) <= 1, $"{moved}");
            tracker = new EditorWindow(GuideStep.Decode(png), click: new Point(400, 100), apply: (_, p) => moved = p) { ShowActivated = false };
            tracker.Show();
            tracker.CropTo(new Int32Rect(0, 0, 200, 200));
            tracker.Undo();
            tracker.Redo();
            tracker.Apply();
            Check("Anleitung: weggeschnittene Klickstelle verschwindet", moved == null, $"{moved}");

            int historyBefore = App.Instance.History.Shots.Count;
            var editor = guide.Edit(guide.Steps[0]);
            await Task.Delay(300);
            editor.AddRedaction(new Rect(0, 0, 100, 40));
            editor.Apply();
            await guide.ThumbsReady;
            Check("Anleitung: Bild im Editor geändert und übernommen", !editor.IsVisible && PixelAt(guide.Steps[0].Step.Load(), 50, 20) == Colors.Black && guide.Steps[0].Step.Click == new Point(400, 40));
            Check("Anleitung: Bilder kommen nicht in den Verlauf", App.Instance.History.Shots.Count == historyBefore);

            // Dateinamen: jede Anleitung bekommt einen eigenen
            var at = new DateTime(2026, 12, 30, 15, 51, 0);
            var title = FileNames.GuideTitle(new[] { "Paint", "Brave", "", "Brave", "Editor" }, at);
            Check("Anleitung: Titel nennt Programme und Uhrzeit", title == "Anleitung Brave, Paint vom 30.12.2026, 15:51" && FileNames.GuideTitle(new[] { "" }, at) == "Anleitung vom 30.12.2026, 15:51", title);
            var names = Directory.CreateDirectory(Path.Combine(outDir, "namen")).FullName;
            foreach (var old in Directory.GetFiles(names)) File.Delete(old);
            var free = FileNames.ForGuide(names, title);
            File.WriteAllText(Path.Combine(names, free + ".pdf"), "");
            var second = FileNames.ForGuide(names, title);
            File.WriteAllText(Path.Combine(names, second + ".html"), "");
            Check("Anleitung: vorhandene PDF- und HTML-Dateien werden nicht vorgeschlagen", free == "Anleitung Brave, Paint vom 30.12.2026, 15-51" && second == free + "_2" && FileNames.ForGuide(names, title) == free + "_3", $"{free} | {second}");

            // Dateien
            var htmlPath = Path.Combine(outDir, "anleitung.html");
            guide.Save(htmlPath);
            var html = File.ReadAllText(htmlPath);
            Check("Anleitung: HTML mit Bildern, Text sicher eingesetzt", html.Split("data:image/png;base64,").Length == 4 && html.Contains("&lt;b&gt;") && !html.Contains("<b>") && !html.Contains("<script") && !guide.HasUnsavedChanges, $"{html.Length} Zeichen");
            var many = Enumerable.Range(1, 9).Select(i => Step(i, i % 2 == 0 ? png : plain)).ToList();
            many[2].Text = string.Join(" ", Enumerable.Repeat("Ein ziemlich langer Text mit Umlauten äöü und Привет 你好.", 12));
            many[4].Text = "https://example.com/" + new string('a', 300);
            many[5].Text = string.Join("\n", Enumerable.Repeat("Zeile", 70)); // länger als eine Seite
            var pdf = Guide.ToPdf("Testanleitung", many);
            File.WriteAllBytes(Path.Combine(outDir, "anleitung.pdf"), pdf);
            var raw = Encoding.Latin1.GetString(pdf);
            int pages = System.Text.RegularExpressions.Regex.Matches(raw, @"/Type\s*/Page\b").Count;
            Check("Anleitung: PDF mit mehreren Seiten", raw.StartsWith("%PDF-") && raw.TrimEnd().EndsWith("%%EOF") && pages is >= 4 and <= 8, $"{pages} Seiten, {pdf.Length} Bytes");
            using (var face = SkiaSharp.SKTypeface.FromFamilyName("Segoe UI"))
            {
                var wrapped = Guide.Wrap("Wort " + new string('m', 200) + " Ende\n\nneu", face, 11.5f, 300);
                Check("Anleitung: Umbruch verliert keinen Text", string.Concat(wrapped).Replace(" ", "") == "Wort" + new string('m', 200) + "Endeneu" && wrapped.Contains(""), $"{wrapped.Count} Zeilen");
            }

            // Für die KI
            Check("Anleitung: bis acht Schritte einzeln", Guide.ToImages(many.Take(8).ToList()).Count == 8);
            var grouped = Guide.ToImages(many);
            Check("Anleitung: mehr Schritte in Sammelbildern", grouped.Count == 5 && grouped.All(g => g != null), $"{grouped.Count} Bilder");
            var most = Guide.ToImages(Enumerable.Repeat(many[0], Guide.MaxStepsToSend).ToList());
            Check("Anleitung: 32 Schritte in acht Bildern", most.Count == 8 && most.All(g => g != null));
            var prompt = Guide.ToPrompt("Titel", many.Take(2).ToList(), null);
            Check("Anleitung: Begleittext mit allen Schritten", prompt.Contains("1. Klick auf „Knopf 1“") && prompt.Contains("2. Klick auf „Knopf 2“") && Guide.ToPrompt("T", many, "Mein Auftrag").StartsWith("Mein Auftrag"));

            // Sensible Daten in Bild und Text
            if (ocr)
            {
                Check("Anleitung: ohne Funde geht es direkt weiter", await guide.Check(true, -1) && !guide.IsWaiting);
                guide.Close();
                guide = new GuideWindow(new[] { Step(1, plain), Step(2, png) }) { ShowActivated = false };
                guide.Show();
                guide.Steps[0].Text = "Schreibe an erika.muster@example.com eine Nachricht";
                bool blocked = !await guide.Check(true, -1) && guide.IsWaiting;
                await Task.Delay(100);
                SaveWindow(guide, Path.Combine(outDir, "anleitung_funde.png"));
                guide.Steps[1].Text += "!";
                bool stale = !guide.IsWaiting; // nach einer Änderung neu prüfen
                await guide.Check(true, -1);
                guide.RedactPending();
                await guide.ThumbsReady;
                Check("Anleitung: Funde halten das Senden auf", blocked && stale);
                Check("Anleitung: Schwärzen gilt für Bild und Text", guide.Steps[0].Text == "Schreibe an [E-Mail] eine Nachricht" && PixelAt(guide.Steps[1].Step.Load(), 200, 45) == Colors.Black && await guide.Check(true, -1), guide.Steps[0].Text);
            }
            else skip("Anleitung: sensible Daten", "keine Windows-Texterkennung");
            guide.Close();
        }

        /// <summary>Alle Texte und Tooltips eines Fensters.</summary>
        private static IEnumerable<string> Texts(DependencyObject o)
        {
            if (o is Window w) yield return w.Title;
            if (o is TextBlock tb && !string.IsNullOrWhiteSpace(tb.Text)) yield return tb.Text;
            if (o is ContentControl { Content: string s }) yield return s;
            if (o is FrameworkElement { ToolTip: string tip }) yield return tip;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                foreach (var t in Texts(VisualTreeHelper.GetChild(o, i))) yield return t;
        }

        /// <summary>Lange Testseite: alle 40 px eine nummerierte Zeile mit wechselndem Text.</summary>
        private static BitmapSource RenderPage(int w, int h, int first = 1000)
        {
            string[] words = { "Rechnung", "Hafen", "Fenster", "Lampe", "Garten", "Zug", "Brief", "Wolke", "Tisch", "Insel", "Karte" };
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                var tf = new Typeface("Segoe UI");
                for (int i = 0; i * 40 < h; i++)
                {
                    var ft = new FormattedText($"{first + i} {words[i * 7 % 11]} {words[i * i % 11]} {words[(i / 11 + i) % 11]}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 20, Brushes.Black, 1.0);
                    dc.DrawText(ft, new Point(24, i * 40 + 6));
                }
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return FromBgra(w, h, Img.Pixels(new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0)));
        }

        private static string Flat(string text) => text?.Replace("\r\n", " ⏎ ");

        /// <summary>QR-Code mit weißem Rand; jedes Feld ist <paramref name="scale"/> Pixel groß.</summary>
        private static BitmapSource RenderQr(string text, int scale)
        {
            var hints = new Dictionary<ZXing.EncodeHintType, object> { [ZXing.EncodeHintType.CHARACTER_SET] = "UTF-8", [ZXing.EncodeHintType.MARGIN] = 4 };
            var bits = new ZXing.QrCode.QRCodeWriter().encode(text, ZXing.BarcodeFormat.QR_CODE, 0, 0, hints);
            int w = bits.Width * scale, h = bits.Height * scale;
            var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                byte v = bits[i % w / scale, i / w / scale] ? (byte)0 : (byte)255;
                px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = v;
                px[i * 4 + 3] = 255;
            }
            return FromBgra(w, h, px);
        }

        private static BitmapSource PasteAt(BitmapSource target, BitmapSource insert, int left, int top)
        {
            byte[] px = Img.Pixels(target), add = Img.Pixels(insert);
            for (int y = 0; y < insert.PixelHeight; y++)
                Buffer.BlockCopy(add, y * insert.PixelWidth * 4, px, ((top + y) * target.PixelWidth + left) * 4, insert.PixelWidth * 4);
            return FromBgra(target.PixelWidth, target.PixelHeight, px);
        }

        private static BitmapSource FromBgra(int w, int h, byte[] px)
        {
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        /// <summary>Kopfzeile + Inhalt + Fußzeile, rechts eine Bildlaufleiste, deren Griff mitwandert.</summary>
        private static BitmapSource Compose(BitmapSource content, BitmapSource bar, int scroll)
        {
            int w = content.PixelWidth, h = content.PixelHeight + 2 * bar.PixelHeight;
            var px = Img.Pixels(bar).Concat(Img.Pixels(content)).Concat(Img.Pixels(bar)).ToArray();
            for (int y = 0; y < h; y++)
            for (int x = w - 16; x < w; x++)
            {
                byte v = y > scroll / 8 && y < scroll / 8 + 90 ? (byte)120 : (byte)225;
                int i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = v;
            }
            return FromBgra(w, h, px);
        }

        /// <summary>Legt ein Bild linksbündig in ein anderes.</summary>
        private static BitmapSource Paste(BitmapSource target, BitmapSource insert, int top)
        {
            int w = target.PixelWidth, copy = Math.Min(w, insert.PixelWidth);
            byte[] px = Img.Pixels(target), ins = Img.Pixels(insert);
            for (int y = 0; y < insert.PixelHeight; y++)
                Buffer.BlockCopy(ins, y * insert.PixelWidth * 4, px, (top + y) * w * 4, copy * 4);
            return FromBgra(w, target.PixelHeight, px);
        }

        private static int MaxDifference(BitmapSource a, BitmapSource b)
        {
            byte[] x = Img.Pixels(a), y = Img.Pixels(b);
            int max = 0;
            for (int i = 0; i < x.Length; i++) max = Math.Max(max, Math.Abs(x[i] - y[i]));
            return max;
        }

        private static bool SamePixels(BitmapSource a, BitmapSource b) =>
            a.PixelWidth == b.PixelWidth && a.PixelHeight == b.PixelHeight && Img.Pixels(a).AsSpan().SequenceEqual(Img.Pixels(b));

        private static string ListNumber(int i) => (1000 + i * 37).ToString();

        /// <summary>Ausschnitt einer langen Liste mit Kopfzeile, wie beim Scrollen mit fixierter Überschrift.</summary>
        private static BitmapSource RenderList(int from, int to)
        {
            string[] names = { "Holzbau", "Elektro", "Metallbau", "Malerei", "Garten", "Dach", "Fliesen" }, towns = { "Berlin", "Hamburg", "Kassel", "Bremen", "Dresden" };
            int[] x = { 5, 180, 270, 380 };
            const int step = 26;
            var rows = new List<string[]> { new[] { "Firma", "Nummer", "Ort" } };
            for (int i = from; i <= to; i++) rows.Add(new[] { names[i % 7] + " Muster", ListNumber(i), towns[i % 5] });
            int h = rows.Count * step + 6;
            var dv = new DrawingVisual();
            RenderOptions.SetEdgeMode(dv, EdgeMode.Aliased);
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 400, h));
                var line = new SolidColorBrush(Color.FromRgb(0xE1, 0xE1, 0xE1));
                for (int r = 0; r <= rows.Count; r++) dc.DrawRectangle(line, null, new Rect(x[0], 2 + r * step, x[^1] - x[0] + 1, 1));
                foreach (int v in x) dc.DrawRectangle(line, null, new Rect(v, 2, 1, rows.Count * step));
                for (int r = 0; r < rows.Count; r++)
                    for (int c = 0; c < 3; c++) dc.DrawText(new FormattedText(rows[r][c], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), 14, Brushes.Black, 1.0), new Point(x[c] + 5, 7 + r * step));
            }
            var rtb = new RenderTargetBitmap(400, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return FromBgra(400, h, Img.Pixels(new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0)));
        }

        /// <summary>Tabellenblatt wie in Excel oder Google Tabellen: Menü darüber, A B C und 1 2 3, helle Linien, Text bis an den Rand.</summary>
        private static BitmapSource RenderSheet()
        {
            string[][] rows = { new[] { "", "A", "B", "C", "D" }, new[] { "1", "Firma", "Branche", "Land", "Note" }, new[] { "2", "Holzbau Muster GmbH", "Schreiner", "Bayern", "gut" }, new[] { "3", "Elektro Beispiel", "Elektriker", "Hessen", "mittel" }, new[] { "4", "Metallbau Test", "Schlosser", "Berlin", "gut" }, new[] { "5", "Malerei Farbe", "Maler", "Hamburg", "schlecht" } };
            int[] x = { 10, 50, 197, 270, 340, 410 };
            const int w = 700, h = 260, top = 70, step = 26;
            var dv = new DrawingVisual();
            RenderOptions.SetEdgeMode(dv, EdgeMode.Aliased);
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                void Write(string s, double left, double y) => dc.DrawText(new FormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), 14, Brushes.Black, 1.0), new Point(left, y));
                Write("Datei     Bearbeiten     Ansicht     Erweiterungen     Hilfe", 20, 25);
                Write("Tabelle1          Anzahl: 1.333          18:37", 20, 236);
                var line = new SolidColorBrush(Color.FromRgb(0xE1, 0xE1, 0xE1));
                for (int r = 0; r <= rows.Length; r++) dc.DrawRectangle(line, null, new Rect(x[0], top + r * step, x[^1] - x[0] + 1, 1));
                foreach (int v in x) dc.DrawRectangle(line, null, new Rect(v, top, 1, rows.Length * step));
                for (int r = 0; r < rows.Length; r++)
                    for (int c = 0; c < 5; c++) Write(rows[r][c], x[c] + 4, top + r * step + 5);
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return FromBgra(w, h, Img.Pixels(new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0)));
        }

        private static BitmapSource RenderTable()
        {
            string[][] rows = { new[] { "Artikel", "Menge", "Preis" }, new[] { "Roter Apfel", "35", "1,20 €" }, new[] { "Birne", "120", "14,90 €" }, new[] { "Pflaume", "48", "2,75 €" } };
            const int w = 620, h = 220;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                var line = new Pen(Brushes.LightGray, 1);
                for (int r = 0; r < rows.Length; r++)
                {
                    dc.DrawLine(line, new Point(20, 62.5 + r * 45), new Point(600, 62.5 + r * 45));
                    for (int c = 0; c < 3; c++)
                    {
                        var ft = new FormattedText(rows[r][c], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 20, Brushes.Black, 1.0);
                        dc.DrawText(ft, new Point(c == 0 ? 30 : (c == 1 ? 360 : 580) - ft.Width, 25 + r * 45)); // Zahlen rechtsbündig
                    }
                }
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return FromBgra(w, h, Img.Pixels(new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0)));
        }

        private static BitmapSource RenderSample()
        {
            string[] rows =
            {
                "Kontakt: max.mustermann@example.com",
                "IBAN: DE89 3704 0044 0532 0130 00",
                "Telefon: +49 170 1234567",
                "Key: sk-ant-api03-Xy7Qw2Lp9Zr4Tn8Vb3Mk6Hd",
                "Normaler Text ohne Daten"
            };
            int w = 760, h = 60 + rows.Length * 44;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                var tf = new Typeface("Segoe UI");
                for (int i = 0; i < rows.Length; i++)
                {
                    var ft = new FormattedText(rows[i], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 24, Brushes.Black, 1.0);
                    dc.DrawText(ft, new Point(30, 30 + i * 44));
                }
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var conv = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, Img.Pixels(conv), w * 4);
            bmp.Freeze();
            return bmp;
        }

        private static Color PixelAt(BitmapSource b, int x, int y)
        {
            var px = new byte[4];
            b.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
            return Color.FromRgb(px[2], px[1], px[0]);
        }

        private static void Save(BitmapSource b, string path) => File.WriteAllBytes(path, Img.Encode(b, "png"));

        private static void SaveWindow(Window w, string path)
        {
            var root = (FrameworkElement)w.Content;
            root.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(w);
            int pw = (int)(root.ActualWidth * dpi.DpiScaleX), ph = (int)(root.ActualHeight * dpi.DpiScaleY);
            var rtb = new RenderTargetBitmap(pw, ph, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            // Hintergrund des Fensters mitzeichnen
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
    }
}
