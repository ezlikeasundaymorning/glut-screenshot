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

        public AppSettings Settings { get; internal set; }
        public HotkeyManager Hotkeys { get; private set; }
        /// <summary>Aktionen, deren Hotkey beim letzten Registrieren belegt war.</summary>
        public HashSet<string> FailedHotkeys { get; } = new();

        private WinForms.NotifyIcon _tray;
        private Mutex _singleInstance;
        private bool _busy;
        private SettingsWindow _settingsWindow;
        private HistoryWindow _historyWindow;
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
                Dispatcher.InvokeAsync(async () => { int fails = await SelfTest.Run(e.Args[1], e.Args.ElementAtOrDefault(2)); Shutdown(fails == 0 ? 0 : 1); });
                return;
            }

            Settings = AppSettings.Load();
            if (!AppCommands.TryParse(e.Args, out var command))
            {
                MessageBox.Show(AppCommands.Help, "Glut");
                Shutdown();
                return;
            }
            _singleInstance = new Mutex(true, "Glut.Screenshot.SingleInstance", out bool first);
            if (!first)
            {
                // Glut läuft schon: Befehl weiterreichen, ohne Befehl die Einstellungen zeigen
                if (AppCommands.TrySend(command ?? AppCommands.Show)) { Shutdown(); return; }
                MessageBox.Show(Lang.T("Glut läuft bereits – das Symbol findest du im Infobereich der Taskleiste.", "Glut is already running. You will find its icon in the notification area of the taskbar."), "Glut");
                Shutdown();
                return;
            }

            if (command == AppCommands.Quit) { Shutdown(); return; }

            DispatcherUnhandledException += (_, ex) =>
            {
                Log.Error("Oberfläche", ex.Exception);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Exception.Message, ToastKind.Error, 6);
                ex.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, ex) => { if (ex.ExceptionObject is Exception x) Log.Error("Absturz", x); };
            TaskScheduler.UnobservedTaskException += (_, ex) => Log.Error("Hintergrund", ex.Exception);

            Hotkeys = new HotkeyManager();
            Hotkeys.Pressed += action =>
            {
                if (action == CancelScroll) _scroll?.Cancel();
                else _ = RunAction(action);
            };

            CreateTray();
            var failed = RegisterHotkeys();

            DragOut.DeleteLeftovers();
            _windows = new WindowCapture();
            _mcp = new McpBridge(HandlePipeRequest);
            _mcp.Start();
            StartUpdateTimer();

            if (AppSettings.BrokenFile != null)
                Toast.Show(Lang.T("Einstellungen zurückgesetzt", "Settings were reset"), Lang.T($"Die Einstellungsdatei war beschädigt. Glut läuft mit Standardwerten, die alte Datei liegt hier: {AppSettings.BrokenFile}", $"The settings file was damaged. Glut is using the defaults, the old file is here: {AppSettings.BrokenFile}"), ToastKind.Error, 15);
            else if (command != null) { } // keine Meldung, sie wäre mit auf dem Bild
            else if (AppSettings.FirstRun)
                new WelcomeWindow(failed).Show();
            else if (failed.Count > 0)
                Toast.Show(Lang.T("Hotkey belegt", "Hotkey already in use"), string.Join(", ", failed) + Lang.T(" – bitte in den Einstellungen eine andere Kombination wählen.", " – please choose another combination in the settings."), ToastKind.Error, 8);
            else if (!Settings.HotkeyHintShown && ClashingHotkeys() is { Count: > 0 } clashing)
            {
                Settings.HotkeyHintShown = true;
                Settings.Save();
                Toast.Show("", "", ToastKind.Info, 15).Update(Lang.T("Hotkeys stören andere Programme", "Hotkeys get in the way of other apps"),
                    string.Join(", ", clashing) + Lang.T(". Klick hier, um sie in den Einstellungen zu ersetzen.", ". Click here to replace them in the settings."), ToastKind.Info, OpenSettings);
            }
            else
                Toast.Show(Lang.T("Glut läuft", "Glut is running"), Lang.T($"Bereich aufnehmen mit {Settings.Hotkeys[Actions.Region]}, an {Ai.Name} senden mit {Settings.Hotkeys[Actions.Claude]}.",
                    $"Capture a region with {Settings.Hotkeys[Actions.Region]}, send to {Ai.Name} with {Settings.Hotkeys[Actions.Claude]}."), ToastKind.Info, 5);

            if (command != null) RunCommand(command);
        }

        // ================= Befehle im Terminal =================

        /// <summary>Die laufende Aktion kam über das Terminal: Auswahl mit den strengen Tasten wie bei Anfragen einer KI.</summary>
        private bool _fromTerminal;

        private Task<McpReply> HandlePipeRequest(string cmd, string mode, int id)
        {
            if (cmd != McpBridge.AppCommand) return HandleMcpRequest(cmd, mode, id);
            if (!AppCommands.IsAllowed(mode)) return Task.FromResult(McpReply.Fail(Lang.T("Unbekannter Befehl: ", "Unknown command: ") + mode));
            // Erst antworten, dann ausführen: der zweite Start soll nicht auf die Aufnahme warten
            Dispatcher.InvokeAsync(() => RunCommand(mode), System.Windows.Threading.DispatcherPriority.Background);
            return Task.FromResult(new McpReply { Ok = true });
        }

        private async void RunCommand(string command)
        {
            if (command is AppCommands.Show or AppCommands.Settings) { OpenSettings(); return; }
            if (command == AppCommands.Quit) { Quit(); return; }
            if (_busy) { await RunAction(command); return; } // beendet höchstens eine laufende Scrollaufnahme
            _fromTerminal = true;
            try { await RunAction(command); }
            finally { _fromTerminal = false; }
        }

        // ================= Updates =================

        /// <summary>Neuere Version, die bei einer Suche gefunden wurde; steht dann im Tray-Menü.</summary>
        private Version _newVersion;
        private System.Windows.Threading.DispatcherTimer _updateTimer;

        private void StartUpdateTimer()
        {
            // Kurz nach dem Start und dann stündlich nachsehen, ob die tägliche Suche fällig ist
            _updateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _updateTimer.Tick += async (_, _) =>
            {
                _updateTimer.Interval = TimeSpan.FromHours(1);
                if (!Settings.CheckForUpdates || !UpdateCheck.IsDue(Settings.LastUpdateCheck, DateTime.Now)) return;
                try
                {
                    var known = _newVersion;
                    var found = await SearchUpdate();
                    if (found != null && found != known)
                        Toast.Show(Lang.T("Neue Version", "New version"), Lang.T($"Glut {found} ist verfügbar. Herunterladen über das Tray-Menü.", $"Glut {found} is available. Download it from the tray menu."), ToastKind.Info, 10);
                }
                catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException) { /* offline → später noch einmal */ }
                catch (Exception ex) { Log.Error("Update-Suche", ex); }
            };
            _updateTimer.Start();
        }

        /// <summary>Fragt GitHub. Gibt die neuere Version zurück oder null, wenn Glut aktuell ist.</summary>
        public async Task<Version> SearchUpdate()
        {
            var latest = await UpdateCheck.LatestAsync();
            Settings.LastUpdateCheck = DateTime.Now;
            Settings.Save();
            _newVersion = UpdateCheck.IsNewer(latest, UpdateCheck.Current) ? latest : null;
            RebuildTrayMenu();
            return _newVersion;
        }

        public static void OpenDownloadPage() => Process.Start(new ProcessStartInfo(UpdateCheck.LatestUrl) { UseShellExecute = true });

        /// <summary>Keine Rückfragen beim Schließen (Selbsttest, Windows wird heruntergefahren).</summary>
        public bool SuppressPrompts { get; private set; }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            SuppressPrompts = true;
            base.OnSessionEnding(e);
        }

        /// <summary>Beendet Glut. Offene Editoren und Textfenster mit ungesicherten Änderungen fragen vorher nach.</summary>
        private void Quit()
        {
            if (_steps != null) { _steps.Finish(); return; } // nichts verlieren: erst die Anleitung zeigen
            foreach (var w in Windows.OfType<Window>().Where(w => w is EditorWindow or TextWindow or GuideWindow).ToList())
            {
                w.Close();
                if (w.IsVisible) return; // „Abbrechen“ gewählt
            }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            DragOut.DeleteAll();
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
            if (_hotkeysPaused) { RebuildTrayMenu(); return failed; }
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
                    failed.Add($"{hk} ({Lang.T("Vorlage", "template")}: {Settings.Templates[i].Name})");
                    FailedHotkeys.Add("tpl:" + i);
                }
            }
            RebuildTrayMenu();
            return failed;
        }

        /// <summary>Hotkeys, die in Browsern oder beim Schreiben stören, z. B. „Strg+A (Alles markieren)“.</summary>
        private List<string> ClashingHotkeys() => Settings.Hotkeys.Values.Concat(Settings.Templates.Select(t => t.Hotkey))
            .Select(h => (Hotkey: h, Conflict: HotkeyAdvice.Find(h))).Where(x => x.Conflict?.Strong == true)
            .Select(x => $"{x.Hotkey} ({x.Conflict.Text})").ToList();

        /// <summary>Alle Hotkeys vorübergehend frei für andere Programme. Gilt bis zum Fortsetzen oder bis zum Neustart.</summary>
        private bool _hotkeysPaused;

        private void ToggleHotkeyPause()
        {
            _hotkeysPaused = !_hotkeysPaused;
            var failed = RegisterHotkeys();
            _tray.Text = _hotkeysPaused ? Lang.T("Glut – Hotkeys pausiert", "Glut – hotkeys paused") : "Glut – Screenshots";
            if (_hotkeysPaused)
                Toast.Show(Lang.T("Hotkeys pausiert", "Hotkeys paused"), Lang.T("Fortsetzen über das Tray-Menü. Aufnehmen geht dort weiterhin.", "Resume from the tray menu. You can still capture from there."), ToastKind.Info, 5);
            else if (failed.Count > 0)
                Toast.Show(Lang.T("Hotkey belegt", "Hotkey already in use"), string.Join(", ", failed), ToastKind.Error, 8);
            else
                Toast.Show(Lang.T("Hotkeys aktiv", "Hotkeys active"), Lang.T("Alle Hotkeys funktionieren wieder.", "All hotkeys work again."), ToastKind.Success);
        }

        public List<string> ApplySettings(AppSettings s)
        {
            // Was während des offenen Einstellungsfensters anderswo geändert wurde, bleibt erhalten
            s.EditorSize = Settings.EditorSize;
            s.LastUpdateCheck = Settings.LastUpdateCheck;
            Settings = s;
            Lang.Set(s.Language);
            Settings.Save();
            History.ApplyLimit(s.HistorySize);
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
                         : id == Actions.Claude ? Lang.T($"Bereich → direkt an {Ai.Name}", $"Region → straight to {Ai.Name}") : label;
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
            if (_newVersion != null) Add(Lang.T($"Glut {_newVersion} herunterladen …", $"Download Glut {_newVersion} …"), "", OpenDownloadPage);
            Add(Lang.T("Bilddatei öffnen …", "Open image file …"), "", OpenImageFile);
            Add(_hotkeysPaused ? Lang.T("Hotkeys fortsetzen", "Resume hotkeys") : Lang.T("Hotkeys pausieren", "Pause hotkeys"), "", ToggleHotkeyPause);
            Add(Lang.T("Einstellungen …", "Settings …"), "", OpenSettings);
            Add(Lang.T("Speicherordner öffnen", "Open save folder"), "", OpenSaveFolder);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            Add(Lang.T("Beenden", "Quit"), "", Quit);
        }

        public void OpenSettings()
        {
            if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        public void OpenHistory()
        {
            if (_historyWindow == null)
            {
                _historyWindow = new HistoryWindow();
                _historyWindow.Closed += (_, _) => _historyWindow = null;
                _historyWindow.Show();
            }
            if (_historyWindow.WindowState == WindowState.Minimized) _historyWindow.WindowState = WindowState.Normal;
            _historyWindow.Activate();
        }

        public void OpenSaveFolder()
        {
            Directory.CreateDirectory(Settings.SaveFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.SaveFolder}\"") { UseShellExecute = true });
        }

        // ================= Abläufe =================

        public async Task RunAction(string action)
        {
            if (action == Actions.Scroll && _scroll != null) { _scroll.Finish(); return; } // zweites Mal drücken = fertig
            if (action == Actions.Steps && _steps != null) { _steps.Finish(); return; }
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
                    case Actions.History: OpenHistory(); break;
                    case Actions.Pin: await CaptureRegionToPin(); break;
                    case Actions.Scroll: await CaptureScrolling(); break;
                    case Actions.Steps: await RecordSteps(); break;
                    case Actions.Clipboard: OpenFromClipboard(); break;
                    default:
                        if (action.StartsWith("tpl:") && int.TryParse(action[4..], out var idx))
                            await CaptureRegionToClaude(idx);
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Aktion " + action, ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
            finally { _busy = false; }
        }

        // ================= Verlauf (nur im Arbeitsspeicher) =================

        public ShotHistory History { get; } = new();

        /// <summary>Macht ein Bild zum letzten Screenshot. Wird nie auf die Festplatte geschrieben.</summary>
        public void SetLatest(BitmapSource img, EditorWindow editor = null)
        {
            if (img != null) History.Add(img, editor, Settings.HistorySize);
        }

        /// <summary>Letzter Screenshot mit allen Schwärzungen und Markierungen aus dem Editor. Nur im UI-Thread aufrufen.</summary>
        public BitmapSource GetLatest() => History.Latest?.Image;

        /// <summary>Der Editor schließt: seinen letzten Stand behalten, nicht das unbearbeitete Original.</summary>
        public void ReleaseEditor(EditorWindow editor) => History.Release(editor);

        // ================= MCP: Anfragen von Claude =================

        /// <summary>
        /// Beantwortet eine Anfrage von GlutMcp.exe: „latest“, „capture“ (mode: region | screen), „list“,
        /// „get“ (id) oder „text“ (id, 0 = letzter). Ältere Screenshots gibt es nur, wenn der Nutzer das erlaubt hat.
        /// </summary>
        public async Task<McpReply> HandleMcpRequest(string cmd, string mode, int id = 0)
        {
            if (!Settings.AllowMcp)
                return McpReply.Fail(Lang.T("Der Zugriff für Claude ist in Glut ausgeschaltet (Einstellungen → An KI senden).", "Access for Claude is switched off in Glut (Settings → Send to AI)."));

            Shot shot;
            if (cmd is "latest" or "get" or "text" or "list")
            {
                // Ohne Erlaubnis nicht einmal verraten, welche Nummern es gibt
                if (!Settings.AllowMcpHistory && (cmd == "list" || id != 0 && id != History.Latest?.Id))
                    return McpReply.Fail(Lang.T("Claude darf nur den letzten Screenshot sehen. Der Nutzer kann den Verlauf in Glut unter Einstellungen → An KI senden freigeben.",
                        "Claude may only see the latest screenshot. The user can allow access to the history in Glut under Settings → Send to AI."));
                if (cmd == "list")
                {
                    Toast.Show(Lang.T("Claude hat den Verlauf aufgelistet", "Claude listed the history"), Lang.T("Nur Uhrzeiten und Bildgrößen, noch keine Bilder.", "Only times and image sizes, no images yet."), ToastKind.Info, 3);
                    return new McpReply
                    {
                        Ok = true,
                        Shots = History.Shots.Select(s => (Shot: s, Img: s.Image)).Select(x => new McpShot(x.Shot.Id, Stamp(x.Shot.At), x.Img.PixelWidth, x.Img.PixelHeight, x.Shot.Editor != null)).ToList()
                    };
                }
                shot = id == 0 ? History.Latest : History.Find(id);
                if (shot == null && id != 0)
                    return McpReply.Fail(Lang.T($"Screenshot {id} ist nicht mehr im Verlauf. list_screenshots zeigt, was noch da ist.", $"Screenshot {id} is no longer in the history. list_screenshots shows what is still there."));
                if (shot == null)
                    return McpReply.Fail(Lang.T($"Es gibt noch keinen Screenshot. Der Nutzer kann einen mit {Settings.Hotkeys[Actions.Region]} aufnehmen, oder du forderst mit capture_screenshot einen neuen an.",
                    $"There is no screenshot yet. The user can take one with {Settings.Hotkeys[Actions.Region]}, or you can request a new one with capture_screenshot."));
            }
            else if (cmd == "capture")
            {
                if (_busy) return McpReply.Fail(Lang.T("In Glut läuft gerade schon eine Aufnahme.", "A capture is already in progress in Glut."));
                _busy = true;
                try
                {
                    // Nie ohne Zustimmung: auch den ganzen Bildschirm muss der Nutzer freigeben
                    var img = await SelectRegion(mode == "screen"
                        ? Lang.T("Claude möchte den ganzen Bildschirm sehen  ·  Strg+Eingabe = erlauben  ·  Bereich aufziehen = nur diesen zeigen  ·  Esc = ablehnen",
                            "Claude wants to see the whole screen  ·  Ctrl+Enter = allow  ·  drag a region = show only that  ·  Esc = decline")
                        : Lang.T("Claude möchte einen Screenshot  ·  Bereich aufziehen  ·  Strg+Klick = Fenster  ·  Strg+Eingabe = ganzer Monitor  ·  Esc = ablehnen",
                            "Claude wants a screenshot  ·  drag a region  ·  Ctrl+click = window  ·  Ctrl+Enter = whole monitor  ·  Esc = decline"),
                        requestedByAi: true);
                    if (img == null) return McpReply.Fail(Lang.T("Der Nutzer hat die Aufnahme abgelehnt.", "The user declined the capture."));
                    shot = History.Latest;
                }
                finally { _busy = false; }
            }
            else return McpReply.Fail(Lang.T("Unbekannter Befehl: ", "Unknown command: ") + cmd);

            return cmd == "text" ? await ReadTextForClaude(shot) : await PrepareForClaude(shot);
        }

        private static string Stamp(DateTime at) => at.ToString("yyyy-MM-dd HH:mm:ss");

        /// <summary>Erkannter Text eines Screenshots. Sensible Stellen werden im Bild geschwärzt, bevor der Text gelesen wird.</summary>
        private async Task<McpReply> ReadTextForClaude(Shot shot)
        {
            var img = shot.Image;
            int redacted = 0;
            var kinds = new HashSet<string>();
            string text;
            try
            {
                for (int pass = 0; ; pass++)
                {
                    var lines = await Ocr.RecognizeTableAsync(img);
                    var hits = Settings.CheckSensitiveBeforeSend ? Ocr.FindSensitive(lines) : new List<SensitiveHit>();
                    if (hits.Count == 0)
                    {
                        // Tabellen als Tabelle, außer es käme erst durch die neue Anordnung etwas Sensibles zum Vorschein
                        text = OcrTable.Find(lines, img)?.ToMarkdown();
                        if (text == null || Settings.CheckSensitiveBeforeSend && TextCheck.Find(text).Count > 0) text = Ocr.ToText(lines);
                        break;
                    }
                    if (pass == 3) throw new InvalidOperationException(Lang.T("Sensible Stellen ließen sich nicht vollständig schwärzen.", "Sensitive parts could not be redacted completely."));
                    img = Img.FillBlack(img, hits.Select(h => h.Box));
                    redacted += hits.Count;
                    foreach (var h in hits) kinds.Add(Lang.Kind(h.Kind));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Text für Claude", ex);
                Toast.Show(Lang.T("Text nicht übergeben", "Text not handed over"), ex.Message, ToastKind.Error, 8);
                return McpReply.Fail(Lang.T("Der Text wurde nicht übergeben: ", "The text was not handed over: ") + ex.Message);
            }
            var kindList = redacted > 0 ? string.Join(", ", kinds) : null;
            Toast.Show(Lang.T("Claude hat den Text gelesen", "Claude read the text"),
                redacted > 0 ? Lang.T($"{redacted} sensible Stelle(n) wurden vorher geschwärzt: {kindList}.", $"{redacted} sensitive item(s) were redacted first: {kindList}.")
                    : Lang.T($"Screenshot von {shot.At:HH:mm:ss}, ohne das Bild.", $"Screenshot taken at {shot.At:HH:mm:ss}, without the image."),
                ToastKind.Success, 4);
            return new McpReply
            {
                Ok = true, Id = shot.Id, TakenAt = Stamp(shot.At), Text = text, Redacted = redacted, RedactedKinds = kindList,
                Width = img.PixelWidth, Height = img.PixelHeight, OriginalWidth = img.PixelWidth, OriginalHeight = img.PixelHeight
            };
        }

        private async Task<McpReply> PrepareForClaude(Shot shot)
        {
            var img = shot.Image;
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
                        kinds = string.Join(", ", hits.Select(h => Lang.Kind(h.Kind)).Distinct());
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Prüfung für Claude", ex);
                    // Ungeprüft wird nichts übergeben
                    Toast.Show(Lang.T("Screenshot nicht übergeben", "Screenshot not handed over"), Lang.T("Die Prüfung auf sensible Daten hat nicht funktioniert: ", "The check for sensitive data did not work: ") + ex.Message, ToastKind.Error, 8);
                    return McpReply.Fail(Lang.T("Die Prüfung auf sensible Daten hat nicht funktioniert, deshalb wurde der Screenshot nicht übergeben: ", "The check for sensitive data did not work, so the screenshot was not handed over: ") + ex.Message
                        + Lang.T(" Der Nutzer kann die Prüfung in Glut unter Einstellungen → An KI senden ausschalten.", " The user can switch the check off in Glut under Settings → Send to AI."));
                }
            }

            int ow = img.PixelWidth, oh = img.PixelHeight;
            var parts = Img.SplitTall(img).Select(p => Img.FitWithin(p, Settings.McpMaxEdge)).ToList();
            var encoded = parts.Select(p =>
            {
                var bytes = Img.Encode(p, "png");
                return bytes.Length <= 800_000 ? new McpImage("image/png", Convert.ToBase64String(bytes)) : new McpImage("image/jpeg", Convert.ToBase64String(Img.Encode(p, "jpg", 85)));
            }).ToList();

            Toast.Show(Lang.T("Claude hat den Screenshot abgerufen", "Claude fetched the screenshot"),
                redacted > 0 ? Lang.T($"{redacted} sensible Stelle(n) wurden vorher geschwärzt: {kinds}.", $"{redacted} sensitive item(s) were redacted first: {kinds}.")
                    : Lang.T($"{ow} × {oh} px, nur aus dem Arbeitsspeicher.", $"{ow} × {oh} px, from memory only."),
                ToastKind.Success, 4);

            return new McpReply
            {
                Ok = true, Id = shot.Id, Mime = encoded[0].Mime, Data = encoded[0].Data, MoreParts = encoded.Count > 1 ? encoded.Skip(1).ToList() : null,
                Width = parts[0].PixelWidth, Height = parts[0].PixelHeight, OriginalWidth = ow, OriginalHeight = oh,
                TakenAt = Stamp(shot.At), Redacted = redacted, RedactedKinds = kinds
            };
        }

        private async Task<BitmapSource> SelectRegion(string hint, bool requestedByAi = false)
        {
            var (img, _) = await SelectArea(hint, requestedByAi);
            SetLatest(img);
            return img;
        }

        /// <summary>Auswahl ohne Eintrag im Verlauf: das Bild und seine Stelle auf dem Bildschirm.</summary>
        private async Task<(BitmapSource Image, Int32Rect Area)> SelectArea(string hint, bool requestedByAi = false)
        {
            if (_fromTerminal && !requestedByAi)
            {
                // Ein Programm könnte den Befehl ausgelöst haben, während der Nutzer tippt
                requestedByAi = true;
                hint = Lang.T("Aufnahme über das Terminal  ·  Bereich aufziehen  ·  Strg+Klick = Fenster  ·  Strg+Eingabe = ganzer Monitor  ·  Esc = abbrechen",
                    "Capture from the terminal  ·  drag a region  ·  Ctrl+click = window  ·  Ctrl+Enter = whole monitor  ·  Esc = cancel");
            }
            var shot = ScreenCapture.CaptureVirtualScreen();
            if (await SelectionOverlay.SelectAsync(shot, hint, requestedByAi) is not { } r) return (null, default);
            return (Img.Crop(shot.Image, r), new Int32Rect(r.X + shot.Left, r.Y + shot.Top, r.Width, r.Height));
        }

        private async Task CaptureRegionToPin()
        {
            var (img, area) = await SelectArea(Lang.T("Bereich zum Anheften aufziehen  ·  Klick = Fenster  ·  Esc = abbrechen", "Drag a region to pin  ·  click = window  ·  Esc = cancel"));
            if (img == null) return;
            SetLatest(img);
            new PinWindow(img, area).Show();
        }

        private const string CancelScroll = "scroll:cancel";
        private ScrollPanel _scroll;

        /// <summary>Der Nutzer scrollt selbst; Glut setzt die Aufnahmen zu einem langen Bild zusammen.</summary>
        private async Task CaptureScrolling()
        {
            var (img, area) = await SelectArea(Lang.T("Bereich aufziehen, der gescrollt wird  ·  Klick = Fenster  ·  Esc = abbrechen", "Drag the region that scrolls  ·  click = window  ·  Esc = cancel"));
            if (img == null) return;
            Toast.HideCurrent();
            _scroll = new ScrollPanel(area);
            // Esc gilt nur während der Scrollaufnahme: der Fokus bleibt in dem Programm, das gescrollt wird
            Hotkeys.Register(CancelScroll, new HotkeyBinding(0, 0x1B));
            BitmapSource result;
            try { result = await _scroll.RunAsync(); }
            finally { _scroll = null; Hotkeys.Unregister(CancelScroll); }
            if (result == null) return;
            new EditorWindow(result).Show();
            if (result.PixelHeight == area.Height)
                Toast.Show(Lang.T("Nichts angefügt", "Nothing added"), Lang.T("Glut hat keinen gescrollten Inhalt erkannt und nur den sichtbaren Bereich aufgenommen.", "Glut did not detect any scrolled content and captured only the visible region."), ToastKind.Info, 7);
        }

        private StepPanel _steps;

        /// <summary>Jeder Klick wird ein Bild. Danach öffnet sich die Anleitung zum Bearbeiten.</summary>
        private async Task RecordSteps()
        {
            Toast.HideCurrent();
            _steps = new StepPanel(new StepRecorder());
            List<GuideStep> steps;
            try { steps = await _steps.RunAsync(); }
            finally { _steps = null; }
            if (steps == null) return;
            if (steps.Count == 0)
            {
                Toast.Show(Lang.T("Keine Schritte", "No steps"), Lang.T("Es wurde kein Klick aufgenommen. Klicks in Programmen, die als Administrator laufen, sieht Glut nicht.", "No click was recorded. Glut cannot see clicks in apps that run as administrator."), ToastKind.Info, 7);
                return;
            }
            var guide = new GuideWindow(steps);
            guide.Show();
            guide.Activate();
        }

        private static void OpenFromClipboard()
        {
            var img = ImageImport.FromClipboard();
            if (img != null) new EditorWindow(img).Show();
            else Toast.Show(Lang.T("Kein Bild", "No image"), Lang.T("In der Zwischenablage liegt weder ein Bild noch eine Bilddatei.", "The clipboard contains neither an image nor an image file."), ToastKind.Error, 5);
        }

        private static void OpenImageFile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = Lang.T("Bild öffnen", "Open image"),
                Filter = Lang.T("Bilder", "Images") + "|" + string.Join(";", ImageImport.Extensions.Select(x => "*" + x))
            };
            if (dlg.ShowDialog() != true) return;
            try { new EditorWindow(ImageImport.FromFile(dlg.FileName)).Show(); }
            catch (Exception ex)
            {
                Log.Error("Bild öffnen", ex);
                Toast.Show(Lang.T("Bild nicht geöffnet", "Image not opened"), ex.Message, ToastKind.Error, 7);
            }
        }

        private static string RegionHint => Lang.T("Bereich aufziehen  ·  Klick = Fenster  ·  Eingabe = ganzer Monitor  ·  Esc = abbrechen", "Drag a region  ·  click = window  ·  Enter = whole monitor  ·  Esc = cancel");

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
                Toast.Show(Lang.T("Kein Fenster", "No window"), Lang.T("Es ist kein Fenster aktiv, das aufgenommen werden kann.", "There is no active window that can be captured."), ToastKind.Error, 4);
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
            if (img == null) { Toast.Show(Lang.T("Kein Fenster", "No window"), Lang.T("Das Fenster ist nicht sichtbar.", "The window is not visible."), ToastKind.Error, 4); return; }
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
            var toast = Toast.Show(Lang.T("Verzögerte Aufnahme", "Delayed capture"), Lang.T($"Aufnahme in {s} s – öffne jetzt das Menü oder den Tooltip.", $"Capturing in {s} s – open the menu or tooltip now."), ToastKind.Info, 0);
            for (int i = s; i > 0; i--)
            {
                toast.Update(Lang.T("Verzögerte Aufnahme", "Delayed capture"), Lang.T($"Aufnahme in {i} s …", $"Capturing in {i} s …"));
                await Task.Delay(1000);
            }
            Toast.Hide(toast);
            await Task.Delay(150); // Meldung verschwinden lassen, bevor der Bildschirm eingefroren wird
            await CaptureRegionToEditor();
        }

        private async Task CaptureRegionToText()
        {
            var img = await SelectRegion(Lang.T("Bereich mit Text aufziehen  ·  Esc = abbrechen", "Drag a region with text  ·  Esc = cancel"));
            if (img == null) return;
            await CopyTextFrom(img);
        }

        /// <summary>Erkennt den Text im Bild und kopiert ihn. Ein Klick auf die Meldung öffnet das Textfenster.</summary>
        public async Task CopyTextFrom(BitmapSource img)
        {
            var toast = Toast.Show(Lang.T("Texterkennung", "Text recognition"), Lang.T("Text wird erkannt …", "Recognizing text …"), ToastKind.Info, 0);
            try
            {
                var read = await RecognizedText.ReadAsync(img);
                var text = read.Text;
                if (string.IsNullOrWhiteSpace(text))
                    toast.Update(Lang.T("Texterkennung", "Text recognition"), Lang.T("Kein Text gefunden.", "No text found."), ToastKind.Error);
                else
                {
                    PrivateClipboard.Retry(() => Clipboard.SetText(text));
                    toast.Update(read.Codes > 0 ? Lang.T("QR-Code gelesen und kopiert", "QR code read and copied") : Lang.T("Text kopiert", "Text copied"),
                        (text.Length > 140 ? text[..140] + " …" : text) + "\n\n" + (read.Table != null
                            ? Lang.T("→ Tabelle erkannt. Hier klicken: als Tabelle senden oder nach Excel kopieren", "→ Table found. Click here: send it as a table or copy it for Excel")
                            : Lang.T("→ Hier klicken: bearbeiten oder als Text senden", "→ Click here: edit or send as text")),
                        ToastKind.Success, () => OpenText(read));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Texterkennung", ex);
                toast.Update(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error);
            }
            toast.CloseAfter(8);
        }

        public static void OpenText(RecognizedText read)
        {
            var w = new TextWindow(read.Text, read.Known, read.Table, read.Rows, read.Dropped);
            w.Show();
            w.Activate();
        }

        /// <summary>Sendet reinen Text an die gewählte KI, samt Begleittext schon in einem Stück.</summary>
        public async Task<SendResult> SendText(string text)
        {
            var ai = Ai;
            var (result, _) = await ClaudeSender.SendAsync(Array.Empty<BitmapSource>(), text, Settings);
            switch (result)
            {
                case SendResult.Pasted:
                    Toast.Show(Lang.T($"An {ai.Name} gesendet", $"Sent to {ai.Name}"), Lang.T("Der Text steht im Eingabefeld. Mit Eingabe abschicken.", "The text is in the input field. Press Enter to submit."), ToastKind.Success);
                    break;
                case SendResult.OpenedInBrowser:
                    Toast.Show(Lang.T($"{ai.Name} wird geöffnet", $"Opening {ai.Name}"), Lang.T("Der Text liegt in der Zwischenablage – sobald die Seite geladen ist, mit Strg+V einfügen.", "The text is in the clipboard – paste it with Ctrl+V once the page has loaded."), ToastKind.Info, 8);
                    break;
                case SendResult.NotFound:
                    Toast.Show(Lang.T($"{ai.Name} nicht gefunden", $"{ai.Name} not found"), Lang.T($"Weder App noch Browser-Tab von {ai.Name} ist offen. Der Text liegt in der Zwischenablage – dort mit Strg+V einfügen.", $"Neither the app nor a browser tab of {ai.Name} is open. The text is in the clipboard – paste it there with Ctrl+V."), ToastKind.Error, 7);
                    break;
                default:
                    Toast.Show(Lang.T($"{ai.Name} nicht im Vordergrund", $"{ai.Name} is not in the foreground"), Lang.T($"Windows hat den Fensterwechsel blockiert. Der Text liegt in der Zwischenablage – in {ai.Name} mit Strg+V einfügen.", $"Windows blocked switching windows. The text is in the clipboard – paste it in {ai.Name} with Ctrl+V."), ToastKind.Error, 7);
                    break;
            }
            return result;
        }

        private async Task CaptureRegionToClaude(int templateIndex)
        {
            var template = templateIndex >= 0 && templateIndex < Settings.Templates.Count ? Settings.Templates[templateIndex] : null;
            var hint = template == null
                ? Lang.T($"Bereich für {Ai.Name} aufziehen  ·  Klick = Fenster  ·  Esc = abbrechen", $"Drag a region for {Ai.Name}  ·  click = window  ·  Esc = cancel")
                : Lang.T($"Bereich für {Ai.Name}: „{template.Name}“  ·  Klick = Fenster  ·  Esc = abbrechen", $"Region for {Ai.Name}: “{template.Name}”  ·  click = window  ·  Esc = cancel");
            var img = await SelectRegion(hint);
            if (img == null) return;

            if (Settings.CheckSensitiveBeforeSend)
            {
                List<SensitiveHit> hits;
                try { hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(img)); }
                catch (Exception ex)
                {
                    Log.Error("Prüfung vor dem Senden", ex);
                    // Nicht ungeprüft senden: Bild zeigen, der Nutzer entscheidet
                    new EditorWindow(img, null, templateIndex).Show();
                    Toast.Show(Lang.T("Noch nicht gesendet", "Not sent yet"), Lang.T($"Die Prüfung auf sensible Daten hat nicht funktioniert ({ex.Message}). Sieh dir das Bild an und sende es dann selbst.", $"The check for sensitive data did not work ({ex.Message}). Look at the image, then send it yourself."), ToastKind.Error, 10);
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

        public Task<SendResult> SendToClaude(BitmapSource img, string prompt) => SendToClaude(new[] { img }, prompt);

        /// <summary>Sendet ein oder mehrere Bilder (in dieser Reihenfolge) an die gewählte KI.</summary>
        public async Task<SendResult> SendToClaude(IReadOnlyList<BitmapSource> images, string prompt)
        {
            var ai = Ai;
            // Lange Scrollaufnahmen in lesbaren Abschnitten senden
            images = images.SelectMany(Img.SplitTall).ToList();
            int n = images.Count;
            var (result, pasted) = await ClaudeSender.SendAsync(images, prompt, Settings);
            bool withText = !string.IsNullOrWhiteSpace(prompt);
            switch (result)
            {
                case SendResult.Interrupted:
                    Toast.Show(Lang.T("Senden unterbrochen", "Sending interrupted"), Lang.T($"Ein anderes Fenster kam nach vorn. {pasted} von {n} Bild(ern) stehen schon in {ai.Name}, der Rest fehlt.", $"Another window came to the front. {pasted} of {n} image(s) are already in {ai.Name}, the rest is missing."), ToastKind.Error, 9);
                    break;
                case SendResult.Pasted when n > 1:
                    Toast.Show(Lang.T($"{n} Bilder an {ai.Name} gesendet", $"{n} images sent to {ai.Name}"), withText
                        ? Lang.T("Bilder und Text stehen im Eingabefeld. Mit Eingabe abschicken.", "Images and text are in the input field. Press Enter to submit.")
                        : Lang.T("Die Bilder stehen im Eingabefeld. Mit Eingabe abschicken.", "The images are in the input field. Press Enter to submit."), ToastKind.Success);
                    break;
                case SendResult.OpenedInBrowser when n > 1:
                    Toast.Show(Lang.T($"{ai.Name} wird geöffnet", $"Opening {ai.Name}"), Lang.T("Sobald die Seite geladen ist, sende die Bilder noch einmal.", "Once the page has loaded, send the images again."), ToastKind.Info, 9);
                    break;
                case SendResult.NotFound when n > 1:
                    Toast.Show(Lang.T($"{ai.Name} nicht gefunden", $"{ai.Name} not found"), Lang.T($"Öffne {ai.Name} und sende die Bilder dann noch einmal.", $"Open {ai.Name}, then send the images again."), ToastKind.Error, 8);
                    break;
                case SendResult.CouldNotFocus when n > 1:
                    Toast.Show(Lang.T($"{ai.Name} nicht im Vordergrund", $"{ai.Name} is not in the foreground"), Lang.T("Windows hat den Fensterwechsel blockiert. Es wurde nichts gesendet, versuch es noch einmal.", "Windows blocked switching windows. Nothing was sent, please try again."), ToastKind.Error, 8);
                    break;
                case SendResult.Pasted:
                    Toast.Show(Lang.T($"An {ai.Name} gesendet", $"Sent to {ai.Name}"), withText
                        ? Lang.T("Bild und Text stehen im Eingabefeld. Mit Eingabe abschicken.", "Image and text are in the input field. Press Enter to submit.")
                        : Lang.T("Das Bild steht im Eingabefeld. Mit Eingabe abschicken.", "The image is in the input field. Press Enter to submit."), ToastKind.Success);
                    break;
                case SendResult.OpenedInBrowser:
                    Toast.Show(Lang.T($"{ai.Name} wird geöffnet", $"Opening {ai.Name}"), Lang.T("Das Bild liegt in der Zwischenablage – sobald die Seite geladen ist, mit Strg+V einfügen.", "The image is in the clipboard – paste it with Ctrl+V once the page has loaded."), ToastKind.Info, 8);
                    break;
                case SendResult.NotFound:
                    Toast.Show(Lang.T($"{ai.Name} nicht gefunden", $"{ai.Name} not found"), Lang.T($"Weder App noch Browser-Tab von {ai.Name} ist offen. Das Bild liegt in der Zwischenablage – dort mit Strg+V einfügen.", $"Neither the app nor a browser tab of {ai.Name} is open. The image is in the clipboard – paste it there with Ctrl+V."), ToastKind.Error, 7);
                    break;
                case SendResult.CouldNotFocus:
                    Toast.Show(Lang.T($"{ai.Name} nicht im Vordergrund", $"{ai.Name} is not in the foreground"), Lang.T($"Windows hat den Fensterwechsel blockiert. Das Bild liegt in der Zwischenablage – in {ai.Name} mit Strg+V einfügen.", $"Windows blocked switching windows. The image is in the clipboard – paste it in {ai.Name} with Ctrl+V."), ToastKind.Error, 7);
                    break;
            }
            return result;
        }
    }
}
