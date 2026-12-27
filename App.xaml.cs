using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Glut.Core;
using Glut.Views;
using WinForms = System.Windows.Forms;

namespace Glut
{
    public partial class App : Application
    {
        public static App Instance => (App)Current;

        public AppSettings Settings { get; private set; }
        public HotkeyManager Hotkeys { get; private set; }
        /// <summary>Aktionen, deren Hotkey beim letzten Registrieren belegt war.</summary>
        public HashSet<string> FailedHotkeys { get; } = new();

        private WinForms.NotifyIcon _tray;
        private Mutex _singleInstance;
        private bool _busy;
        private SettingsWindow _settingsWindow;
        private McpBridge _mcp;
        private WindowCapture _windows;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length >= 2 && e.Args[0] == "--selftest")
            {
                Settings = AppSettings.Load();
                Hotkeys = new HotkeyManager();
                SuppressPrompts = true;
                Dispatcher.InvokeAsync(async () => { await SelfTest.Run(e.Args[1]); Shutdown(); });
                return;
            }

            _singleInstance = new Mutex(true, "Glut.Screenshot.SingleInstance", out bool first);
            if (!first)
            {
                MessageBox.Show("Glut läuft bereits – das Symbol findest du im Infobereich der Taskleiste.", "Glut");
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (_, ex) =>
            {
                Toast.Show("Fehler", ex.Exception.Message, ToastKind.Error, 6);
                ex.Handled = true;
            };

            Settings = AppSettings.Load();
            Hotkeys = new HotkeyManager();
            Hotkeys.Pressed += action => _ = RunAction(action);

            CreateTray();
            var failed = RegisterHotkeys();

            _windows = new WindowCapture();
            _mcp = new McpBridge(HandleMcpRequest);
            _mcp.Start();

            if (failed.Count > 0)
                Toast.Show("Hotkey belegt", $"{string.Join(", ", failed)} – bitte in den Einstellungen eine andere Kombination wählen.", ToastKind.Error, 8);
            else
                Toast.Show("Glut läuft", $"Bereich aufnehmen mit {Settings.Hotkeys[Actions.Region]}, an {Ai.Name} senden mit {Settings.Hotkeys[Actions.Claude]}.", ToastKind.Info, 5);
        }

        /// <summary>Keine Rückfragen beim Schließen (Selbsttest, Windows wird heruntergefahren).</summary>
        public bool SuppressPrompts { get; private set; }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            SuppressPrompts = true;
            base.OnSessionEnding(e);
        }

        /// <summary>Beendet Glut. Offene Editoren mit ungesicherten Markierungen fragen vorher nach.</summary>
        private void Quit()
        {
            foreach (var w in Windows.OfType<EditorWindow>().ToList())
            {
                w.Close();
                if (w.IsVisible) return; // „Abbrechen“ gewählt
            }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _mcp?.Dispose();
            _windows?.Dispose();
            Hotkeys?.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            base.OnExit(e);
        }

        // ================= Hotkeys =================

        /// <summary>Registriert alle Hotkeys neu. Gibt die Beschreibungen der belegten Kombinationen zurück.</summary>
        public List<string> RegisterHotkeys()
        {
            Hotkeys.UnregisterAll();
            FailedHotkeys.Clear();
            var failed = new List<string>();
            foreach (var (id, label) in Actions.All)
                if (Settings.Hotkeys.TryGetValue(id, out var hk) && !Hotkeys.Register(id, hk))
                {
                    failed.Add($"{hk} ({label})");
                    FailedHotkeys.Add(id);
                }
            for (int i = 0; i < Settings.Templates.Count; i++)
            {
                var hk = Settings.Templates[i].Hotkey;
                if (!Hotkeys.Register("tpl:" + i, hk))
                {
                    failed.Add($"{hk} (Vorlage „{Settings.Templates[i].Name}“)");
                    FailedHotkeys.Add("tpl:" + i);
                }
            }
            RebuildTrayMenu();
            return failed;
        }

        public List<string> ApplySettings(AppSettings s)
        {
            Settings = s;
            Settings.Save();
            return RegisterHotkeys();
        }

        // ================= Tray =================

        private void CreateTray()
        {
            _tray = new WinForms.NotifyIcon
            {
                Icon = AppIcon.TrayIcon(),
                Text = "Glut – Screenshots",
                Visible = true,
                ContextMenuStrip = new WinForms.ContextMenuStrip
                {
                    Renderer = new GlutMenuRenderer(),
                    Font = new System.Drawing.Font("Segoe UI", 9.5f),
                    ShowImageMargin = false,
                    Padding = new WinForms.Padding(0, 4, 0, 4)
                }
            };
            _tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) _ = RunAction(Actions.Region); };
        }

        private void RebuildTrayMenu()
        {
            if (_tray == null) return;
            var menu = _tray.ContextMenuStrip;
            menu.Items.Clear();

            void Add(string text, string shortcut, Action click)
            {
                var item = new WinForms.ToolStripMenuItem(text) { ShortcutKeyDisplayString = shortcut, Padding = new WinForms.Padding(4, 3, 4, 3) };
                item.Click += (_, _) => click();
                menu.Items.Add(item);
            }

            foreach (var (id, label) in Actions.All)
            {
                var hk = Settings.Hotkeys.TryGetValue(id, out var b) ? b : null;
                var text = id == Actions.Delayed ? $"{label} ({Settings.DelaySeconds} s)"
                         : id == Actions.Claude ? $"Bereich → direkt an {Ai.Name}" : label;
                Add(text, hk?.IsEmpty == false ? hk.ToString() : "", () => _ = RunAction(id));
            }
            if (Settings.Templates.Count > 0)
            {
                menu.Items.Add(new WinForms.ToolStripSeparator());
                for (int i = 0; i < Settings.Templates.Count; i++)
                {
                    int idx = i;
                    var t = Settings.Templates[i];
                    Add($"{Ai.Name}: {t.Name}", t.Hotkey.IsEmpty ? "" : t.Hotkey.ToString(), () => _ = RunAction("tpl:" + idx));
                }
            }
            menu.Items.Add(new WinForms.ToolStripSeparator());
            Add("Einstellungen …", "", OpenSettings);
            Add("Speicherordner öffnen", "", OpenSaveFolder);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            Add("Beenden", "", Quit);
        }

        public void OpenSettings()
        {
            if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        public void OpenSaveFolder()
        {
            Directory.CreateDirectory(Settings.SaveFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.SaveFolder}\"") { UseShellExecute = true });
        }

        // ================= Abläufe =================

        public async Task RunAction(string action)
        {
            if (_busy) return; // läuft schon eine Aufnahme
            _busy = true;
            try
            {
                switch (action)
                {
                    case Actions.Region: await CaptureRegionToEditor(); break;
                    case Actions.Window: await CaptureWindowToEditor(); break;
                    case Actions.Fullscreen: CaptureMonitorToEditor(); break;
                    case Actions.Claude: await CaptureRegionToClaude(Settings.DefaultTemplateIndex); break;
                    case Actions.Ocr: await CaptureRegionToText(); break;
                    case Actions.Delayed: await DelayedCapture(); break;
                    default:
                        if (action.StartsWith("tpl:") && int.TryParse(action[4..], out var idx))
                            await CaptureRegionToClaude(idx);
                        break;
                }
            }
            catch (Exception ex)
            {
                Toast.Show("Fehler", ex.Message, ToastKind.Error, 6);
            }
            finally { _busy = false; }
        }

        // ================= Letzter Screenshot (nur im Arbeitsspeicher) =================

        private readonly object _latestLock = new();
        private BitmapSource _latest;
        private DateTime _latestAt;
        private EditorWindow _latestEditor; // solange offen: der letzte Screenshot ist der aktuelle Stand dieses Editors

        /// <summary>Merkt sich den letzten Screenshot für den MCP-Server. Wird nie auf die Festplatte geschrieben.</summary>
        public void SetLatest(BitmapSource img, EditorWindow editor = null)
        {
            if (img == null) return;
            if (!img.IsFrozen) img.Freeze();
            lock (_latestLock) { _latest = img; _latestAt = DateTime.Now; _latestEditor = editor; }
        }

        /// <summary>Letzter Screenshot mit allen Schwärzungen und Markierungen aus dem Editor. Nur im UI-Thread aufrufen.</summary>
        public (BitmapSource Image, DateTime At) GetLatest()
        {
            if (_latestEditor != null) _latest = _latestEditor.Flatten(commitText: false);
            lock (_latestLock) return (_latest, _latestAt);
        }

        /// <summary>Der Editor schließt: seinen letzten Stand behalten, nicht das unbearbeitete Original.</summary>
        public void ReleaseEditor(EditorWindow editor)
        {
            if (_latestEditor != editor) return;
            _latest = editor.Flatten(commitText: false);
            _latestEditor = null;
        }

        // ================= MCP: Anfragen von Claude =================

        /// <summary>Beantwortet eine Anfrage von GlutMcp.exe: „latest“ oder „capture“ (mode: region | screen).</summary>
        public async Task<McpReply> HandleMcpRequest(string cmd, string mode)
        {
            if (!Settings.AllowMcp)
                return McpReply.Fail("Der Zugriff für Claude ist in Glut ausgeschaltet (Einstellungen → An KI senden).");

            BitmapSource img;
            DateTime at;
            if (cmd == "latest")
            {
                (img, at) = GetLatest();
                if (img == null)
                    return McpReply.Fail($"Es gibt noch keinen Screenshot. Der Nutzer kann einen mit {Settings.Hotkeys[Actions.Region]} aufnehmen, oder du forderst mit capture_screenshot einen neuen an.");
            }
            else if (cmd == "capture")
            {
                if (_busy) return McpReply.Fail("In Glut läuft gerade schon eine Aufnahme.");
                _busy = true;
                try
                {
                    // Nie ohne Zustimmung: auch den ganzen Bildschirm muss der Nutzer freigeben
                    img = await SelectRegion(mode == "screen"
                        ? "Claude möchte den ganzen Bildschirm sehen  ·  Strg+Eingabe = erlauben  ·  Bereich aufziehen = nur diesen zeigen  ·  Esc = ablehnen"
                        : "Claude möchte einen Screenshot  ·  Bereich aufziehen  ·  Strg+Eingabe = ganzer Monitor  ·  Esc = ablehnen",
                        requestedByAi: true);
                    if (img == null) return McpReply.Fail("Der Nutzer hat die Aufnahme abgelehnt.");
                    at = DateTime.Now;
                }
                finally { _busy = false; }
            }
            else return McpReply.Fail("Unbekannter Befehl: " + cmd);

            return await PrepareForClaude(img, at);
        }

        private async Task<McpReply> PrepareForClaude(BitmapSource img, DateTime at)
        {
            int redacted = 0;
            string kinds = null;
            if (Settings.CheckSensitiveBeforeSend)
            {
                try
                {
                    var hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(img));
                    if (hits.Count > 0)
                    {
                        // Ohne Editor gibt es keine Rückfrage → alle Funde schwärzen
                        img = Img.FillBlack(img, hits.Select(h => h.Box));
                        redacted = hits.Count;
                        kinds = string.Join(", ", hits.Select(h => h.Kind).Distinct());
                    }
                }
                catch (Exception ex)
                {
                    // Ungeprüft wird nichts übergeben
                    Toast.Show("Screenshot nicht übergeben", "Die Prüfung auf sensible Daten hat nicht funktioniert: " + ex.Message, ToastKind.Error, 8);
                    return McpReply.Fail("Die Prüfung auf sensible Daten hat nicht funktioniert, deshalb wurde der Screenshot nicht übergeben: " + ex.Message
                        + " Der Nutzer kann die Prüfung in Glut unter Einstellungen → An KI senden ausschalten.");
                }
            }

            int ow = img.PixelWidth, oh = img.PixelHeight;
            var scaled = Img.FitWithin(img, Settings.McpMaxEdge);
            var bytes = Img.Encode(scaled, "png");
            var mime = "image/png";
            if (bytes.Length > 800_000) { bytes = Img.Encode(scaled, "jpg", 85); mime = "image/jpeg"; }

            Toast.Show("Claude hat den Screenshot abgerufen",
                redacted > 0 ? $"{redacted} sensible Stelle(n) wurden vorher geschwärzt: {kinds}." : $"{ow} × {oh} px, nur aus dem Arbeitsspeicher.",
                ToastKind.Success, 4);

            return new McpReply
            {
                Ok = true, Mime = mime, Data = Convert.ToBase64String(bytes),
                Width = scaled.PixelWidth, Height = scaled.PixelHeight, OriginalWidth = ow, OriginalHeight = oh,
                TakenAt = at.ToString("yyyy-MM-dd HH:mm:ss"), Redacted = redacted, RedactedKinds = kinds
            };
        }

        private async Task<BitmapSource> SelectRegion(string hint, bool requestedByAi = false)
        {
            var shot = ScreenCapture.CaptureVirtualScreen();
            var rect = await SelectionOverlay.SelectAsync(shot, hint, requestedByAi);
            var img = rect == null ? null : Img.Crop(shot.Image, rect.Value);
            SetLatest(img);
            return img;
        }

        private const string RegionHint = "Bereich aufziehen  ·  Eingabe = ganzer Monitor  ·  Esc = abbrechen";

        private async Task CaptureRegionToEditor()
        {
            var img = await SelectRegion(RegionHint);
            if (img != null) new EditorWindow(img).Show();
        }

        private async Task CaptureWindowToEditor()
        {
            // Über das Tray-Menü ist gerade Glut/die Taskleiste aktiv → das zuletzt aktive fremde Fenster nehmen
            var hwnd = _windows.Target();
            if (hwnd == IntPtr.Zero)
            {
                Toast.Show("Kein Fenster", "Es ist kein Fenster aktiv, das aufgenommen werden kann.", ToastKind.Error, 4);
                return;
            }
            var root = Native.GetAncestor(Native.GetForegroundWindow(), Native.GA_ROOT);
            if (root != hwnd)
            {
                // Menü ausblenden lassen und das Zielfenster wieder nach vorn holen
                await Task.Delay(150);
                ClaudeSender.Activate(hwnd);
                await Task.Delay(250);
            }
            var img = WindowCapture.Capture(hwnd);
            if (img == null) { Toast.Show("Kein Fenster", "Das Fenster ist nicht sichtbar.", ToastKind.Error, 4); return; }
            new EditorWindow(img).Show();
        }

        private void CaptureMonitorToEditor()
        {
            var m = ScreenCapture.MonitorUnderCursor();
            new EditorWindow(ScreenCapture.CaptureRect(m.X, m.Y, m.Width, m.Height)).Show();
        }

        private async Task DelayedCapture()
        {
            int s = Settings.DelaySeconds;
            var toast = Toast.Show("Verzögerte Aufnahme", $"Aufnahme in {s} s – öffne jetzt das Menü oder den Tooltip.", ToastKind.Info, 0);
            for (int i = s; i > 0; i--)
            {
                toast.Update("Verzögerte Aufnahme", $"Aufnahme in {i} s …");
                await Task.Delay(1000);
            }
            Toast.Hide(toast);
            await Task.Delay(150); // Meldung verschwinden lassen, bevor der Bildschirm eingefroren wird
            await CaptureRegionToEditor();
        }

        private async Task CaptureRegionToText()
        {
            var img = await SelectRegion("Bereich mit Text aufziehen  ·  Esc = abbrechen");
            if (img == null) return;
            var toast = Toast.Show("Texterkennung", "Text wird erkannt …", ToastKind.Info, 0);
            var lines = await Ocr.RecognizeAsync(img);
            var text = Ocr.ToText(lines);
            if (string.IsNullOrWhiteSpace(text))
            {
                toast.Update("Texterkennung", "Kein Text gefunden.", ToastKind.Error);
            }
            else
            {
                PrivateClipboard.Retry(() => Clipboard.SetText(text));
                var preview = text.Length > 140 ? text[..140] + " …" : text;
                toast.Update("Text kopiert", preview, ToastKind.Success);
            }
            toast.CloseAfter(5);
        }

        private async Task CaptureRegionToClaude(int templateIndex)
        {
            var template = templateIndex >= 0 && templateIndex < Settings.Templates.Count ? Settings.Templates[templateIndex] : null;
            var hint = template == null
                ? $"Bereich für {Ai.Name} aufziehen  ·  Esc = abbrechen"
                : $"Bereich für {Ai.Name}: „{template.Name}“  ·  Esc = abbrechen";
            var img = await SelectRegion(hint);
            if (img == null) return;

            if (Settings.CheckSensitiveBeforeSend)
            {
                List<SensitiveHit> hits;
                try { hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(img)); }
                catch (Exception ex)
                {
                    // Nicht ungeprüft senden: Bild zeigen, der Nutzer entscheidet
                    new EditorWindow(img, null, templateIndex).Show();
                    Toast.Show("Noch nicht gesendet", $"Die Prüfung auf sensible Daten hat nicht funktioniert ({ex.Message}). Sieh dir das Bild an und sende es dann selbst.", ToastKind.Error, 10);
                    return;
                }
                if (hits.Count > 0)
                {
                    // Erst prüfen lassen, dann senden
                    new EditorWindow(img, hits, templateIndex).Show();
                    return;
                }
            }
            await SendToClaude(img, template?.Text);
        }

        /// <summary>Die in den Einstellungen gewählte KI.</summary>
        public AiTarget Ai => AiTargets.Resolve(Settings);

        public async Task<SendResult> SendToClaude(BitmapSource img, string prompt)
        {
            var ai = Ai;
            var result = await ClaudeSender.SendAsync(img, prompt, Settings);
            string what = "Bild" + (string.IsNullOrWhiteSpace(prompt) ? "" : " und Text");
            switch (result)
            {
                case SendResult.Pasted:
                    Toast.Show($"An {ai.Name} gesendet", $"{what} stehen im Eingabefeld. Mit Eingabe abschicken.", ToastKind.Success);
                    break;
                case SendResult.OpenedInBrowser:
                    Toast.Show($"{ai.Name} wird geöffnet", "Das Bild liegt in der Zwischenablage – sobald die Seite geladen ist, mit Strg+V einfügen.", ToastKind.Info, 8);
                    break;
                case SendResult.NotFound:
                    Toast.Show($"{ai.Name} nicht gefunden", $"Weder App noch Browser-Tab von {ai.Name} ist offen. Das Bild liegt in der Zwischenablage – dort mit Strg+V einfügen.", ToastKind.Error, 7);
                    break;
                case SendResult.CouldNotFocus:
                    Toast.Show($"{ai.Name} nicht im Vordergrund", $"Windows hat den Fensterwechsel blockiert. Das Bild liegt in der Zwischenablage – in {ai.Name} mit Strg+V einfügen.", ToastKind.Error, 7);
                    break;
            }
            return result;
        }
    }
}
