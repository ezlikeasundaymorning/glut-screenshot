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
        public static async Task<int> Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var log = new StringBuilder();
            int fails = 0;
            void Skip(string name, string why) => log.AppendLine($"SKIP  {name}  –  {why}");
            Lang.Set(Lang.De); // Vergleichstexte sind deutsch, Englisch wird in Abschnitt 9 geprüft
            void Check(string name, bool ok, string detail = "")
            {
                log.AppendLine($"{(ok ? "OK  " : "FAIL")}  {name}{(detail.Length > 0 ? "  –  " + detail : "")}");
                if (!ok) fails++;
            }

            try
            {
                // 1) Einstellungen
                var s = new AppSettings();
                var clone = s.Clone();
                Check("Einstellungen: Standard-Hotkeys", clone.Hotkeys[Actions.Region].ToString() == "Strg+Umschalt+1", clone.Hotkeys[Actions.Region].ToString());
                Check("Einstellungen: Vorlagen", clone.Templates.Count == 4);
                Check("Einstellungen: Verlauf ist für Claude zunächst gesperrt", !clone.AllowMcpHistory);
                var defs = Actions.Defaults().Values.ToList();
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
                ed.PixelateRegion(new Int32Rect(30, 30, 100, 30));
                Check("Verschieben: verpixelte Stelle bleibt fest", !ed.SelectAt(new Point(60, 45)));
                ed.Close();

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
                Check("Auswahl: Fenster hell, Umgebung abgedunkelt", PixelAt(over, 480, 230).G > 200 && PixelAt(over, 700, 230).G < 140);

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
                await Task.Delay(400);
                SaveWindow(hw, Path.Combine(outDir, "verlauf.png"));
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

                // 6) Einstellungen
                var settings = new SettingsWindow { ShowActivated = false };
                settings.Show();
                await Task.Delay(800);
                SaveWindow(settings, Path.Combine(outDir, "einstellungen.png"));
                if (settings.FindName("AiTargetPanel") is FrameworkElement aiPanel)
                {
                    aiPanel.BringIntoView(new Rect(0, -40, 10, 400));
                    await Task.Delay(400);
                    SaveWindow(settings, Path.Combine(outDir, "einstellungen_ki.png"));
                }
                foreach (var name in new[] { "ChkSensitive", "ChkRestore", "ChkMcp", "ChkMcpHistory", "ChkAutostart" })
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
                toast.Close();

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
                var historyEn = new HistoryWindow { ShowActivated = false };
                historyEn.Show();
                await Task.Delay(300);
                CheckEnglish("Verlauf", Texts(historyEn));
                historyEn.Close();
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
