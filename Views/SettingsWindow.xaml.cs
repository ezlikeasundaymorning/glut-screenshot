using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Glut.Core;
using WinForms = System.Windows.Forms;

namespace Glut.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _s;
        private readonly List<(string Id, string Label, HotkeyBox Box, TextBlock State)> _actionRows = new();
        private readonly List<(PromptTemplate T, HotkeyBox Box, TextBlock State)> _templateRows = new();
        /// <summary>Ergebnis der Prüfung „von Windows oder einer anderen App belegt“ je Feld.</summary>
        private readonly Dictionary<HotkeyBox, bool> _externallyTaken = new();

        public SettingsWindow()
        {
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);

            _s = App.Instance.Settings.Clone();

            BuildHotkeyRows();
            BuildTemplateRows();
            BuildDefaultTemplateChoice();
            BuildAiTargetChoice();

            LangAuto.IsChecked = _s.Language != Lang.De && _s.Language != Lang.En;
            LangDe.IsChecked = _s.Language == Lang.De;
            LangEn.IsChecked = _s.Language == Lang.En;
            ChkSensitive.IsChecked = _s.CheckSensitiveBeforeSend;
            TxtTerms.Text = string.Join(Environment.NewLine, _s.SensitiveTerms);
            ChkRestore.IsChecked = _s.RestoreClipboard;
            ChkMcp.IsChecked = _s.AllowMcp;
            ChkMcpHistory.IsChecked = _s.AllowMcpHistory;
            (_s.HistorySize switch { <= 1 => Hist1, <= 5 => Hist5, <= 10 => Hist10, _ => Hist20 }).IsChecked = true;
            ChkAutostart.IsChecked = Autostart.IsEnabled(); // echter Zustand aus der Registry
            ChkStartMenu.IsChecked = StartMenu.IsEnabled();
            ChkUpdates.IsChecked = _s.CheckForUpdates;
            Delay3.IsChecked = _s.DelaySeconds == 3;
            Delay5.IsChecked = _s.DelaySeconds == 5;
            Delay10.IsChecked = _s.DelaySeconds == 10;
            TxtFolder.Text = _s.SaveFolder;
            (_s.Format switch { "jpg" => FmtJpg, "webp" => FmtWebp, "pdf" => FmtPdf, _ => FmtPng }).IsChecked = true;
            TxtFileName.Text = _s.FileNamePattern == "" ? FileNames.Default : _s.FileNamePattern;

            // Beim Öffnen: welche Kombinationen konnten nicht registriert werden?
            foreach (var row in _actionRows) _externallyTaken[row.Box] = App.Instance.FailedHotkeys.Contains(row.Id);
            for (int i = 0; i < _templateRows.Count; i++) _externallyTaken[_templateRows[i].Box] = App.Instance.FailedHotkeys.Contains("tpl:" + i);
            Validate();
        }

        private string ChosenFormat => FmtJpg.IsChecked == true ? "jpg" : FmtWebp.IsChecked == true ? "webp" : FmtPdf.IsChecked == true ? "pdf" : "png";

        /// <summary>Zeigt, wie eine Datei mit dieser Vorlage heißen würde.</summary>
        private void OnFileNameChanged(object sender, RoutedEventArgs e)
        {
            if (FileNameExample == null) return; // das Fenster entsteht gerade erst
            FileNameExample.Text = Lang.T("Beispiel: ", "Example: ") + FileNames.Build(FileNames.ToSetting(TxtFileName.Text), DateTime.Now, ChosenFormat) + "\n"
                + Lang.T("Glut ersetzt {datum}, {zeit} und {nr} (fortlaufende Nummer). Leer = Vorgabe.", "Glut replaces {date}, {time} and {no} (running number). Empty = default.");
        }

        // ================= Hotkeys =================

        private void BuildHotkeyRows()
        {
            HotkeyGrid.RowDefinitions.Clear();
            HotkeyGrid.Children.Clear();
            _actionRows.Clear();
            int r = 0;
            foreach (var (id, label) in Actions.All)
            {
                HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lbl = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
                var box = new HotkeyBox { Binding = _s.Hotkeys.TryGetValue(id, out var b) ? b : new HotkeyBinding(), Margin = new Thickness(0, 3, 0, 3) };
                var state = StateText();
                box.BindingChanged += OnBindingChanged;
                Grid.SetRow(lbl, r); Grid.SetRow(box, r); Grid.SetRow(state, r);
                Grid.SetColumn(box, 1); Grid.SetColumn(state, 2);
                HotkeyGrid.Children.Add(lbl); HotkeyGrid.Children.Add(box); HotkeyGrid.Children.Add(state);
                _actionRows.Add((id, label, box, state));
                r++;
            }
        }

        private static TextBlock StateText() => new()
        {
            FontFamily = (FontFamily)Application.Current.Resources["Mono"],
            FontSize = 11,
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };

        private void OnBindingChanged(HotkeyBox box)
        {
            // Hotkeys sind gerade abgemeldet → die Prüfung erfasst nur fremde Belegungen
            _externallyTaken[box] = !App.Instance.Hotkeys.IsFree(box.Binding);
            Validate();
        }

        /// <summary>Prüft alle Felder auf Doppelbelegung, fremde Belegung und die Druck-Taste.</summary>
        private bool Validate()
        {
            var all = _actionRows.Select(r => (Name: r.Label, r.Box, r.State))
                .Concat(_templateRows.Select(r => (Name: Lang.T($"Vorlage „{r.T.Name}“", $"Template “{r.T.Name}”"), r.Box, r.State))).ToList();
            bool ok = true, usesPrint = false, clashing = false;

            foreach (var row in all)
            {
                var b = row.Box.Binding;
                if (b.IsEmpty) { SetState(row.State, Lang.T("kein Hotkey", "no hotkey"), "Muted"); continue; }
                if (b.Key == 0x2C) usesPrint = true;

                var dup = all.FirstOrDefault(o => o.Box != row.Box && o.Box.Binding.SameAs(b));
                if (dup.Box != null) { SetState(row.State, Lang.T($"✕ doppelt: {dup.Name}", $"✕ duplicate: {dup.Name}"), "Error"); ok = false; }
                else if (_externallyTaken.TryGetValue(row.Box, out var taken) && taken)
                    SetState(row.State, Lang.T("✕ von Windows oder anderer App belegt", "✕ used by Windows or another app"), "Error");
                else if (HotkeyAdvice.Find(b) is { } conflict)
                {
                    if (conflict.Strong) { SetState(row.State, Lang.T("! stört: ", "! clashes: ") + conflict.Text, "Accent"); clashing = true; }
                    else SetState(row.State, Lang.T("✓ frei, außer in ", "✓ available, except in ") + conflict.Text, "Success");
                }
                else SetState(row.State, Lang.T("✓ frei", "✓ available"), "Success");
            }

            PrintNotice.Visibility = usesPrint && HotkeyManager.PrintScreenUsedBySnippingTool() ? Visibility.Visible : Visibility.Collapsed;
            BtnReplaceClashing.Visibility = clashing ? Visibility.Visible : Visibility.Collapsed;
            return ok;
        }

        private void OnReplaceClashing(object sender, RoutedEventArgs e)
        {
            // Eigene Hotkeys kurz abmelden, sonst gelten sie als belegt
            App.Instance.Hotkeys.UnregisterAll();
            try { ReplaceClashing(App.Instance.Hotkeys.IsFree); }
            finally { App.Instance.RegisterHotkeys(); }
        }

        internal void ReplaceClashing(Func<HotkeyBinding, bool> isFree)
        {
            var boxes = _actionRows.ToDictionary(r => r.Id, r => r.Box);
            for (int i = 0; i < _templateRows.Count; i++) boxes["tpl:" + i] = _templateRows[i].Box;
            var replaced = HotkeyAdvice.Replacements(boxes.ToDictionary(b => b.Key, b => b.Value.Binding), isFree);
            foreach (var (id, hotkey) in replaced)
            {
                boxes[id].Binding = hotkey;
                _externallyTaken[boxes[id]] = false;
            }
            foreach (var row in _templateRows) row.T.Hotkey = row.Box.Binding.Clone();
            Validate();
            Status.Foreground = (Brush)FindResource("Muted");
            Status.Text = Lang.T($"{replaced.Count} Hotkeys ersetzt – mit „Speichern“ übernehmen.", $"{replaced.Count} hotkeys replaced – apply them with “Save”.");
        }

        private static void SetState(TextBlock t, string text, string brushKey)
        {
            t.Text = text;
            t.Foreground = (Brush)Application.Current.Resources[brushKey];
        }

        private void OnResetHotkeys(object sender, RoutedEventArgs e)
        {
            var d = Actions.Defaults();
            foreach (var row in _actionRows)
            {
                row.Box.Binding = d[row.Id];
                _externallyTaken[row.Box] = false;
            }
            Validate();
            Status.Text = Lang.T("Standard-Hotkeys eingesetzt – mit „Speichern“ übernehmen.", "Default hotkeys filled in – apply them with “Save”.");
        }

        private void OnOpenPrintSetting(object sender, RoutedEventArgs e) =>
            Process.Start(new ProcessStartInfo("ms-settings:easeofaccess-keyboard") { UseShellExecute = true });

        // ================= Vorlagen =================

        private void BuildTemplateRows()
        {
            TemplateRows.Children.Clear();
            var old = _templateRows.ToDictionary(r => r.T, r => r.Box);
            _templateRows.Clear();
            foreach (var t in _s.Templates)
            {
                var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });

                var name = new TextBox { Text = t.Name };
                name.TextChanged += (_, _) => { t.Name = name.Text; BuildDefaultTemplateChoice(); };
                var text = new TextBox { Text = t.Text, Margin = new Thickness(8, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
                text.TextChanged += (_, _) => t.Text = text.Text;
                var box = new HotkeyBox { Binding = t.Hotkey, Margin = new Thickness(8, 0, 0, 0), Width = 170 };
                box.BindingChanged += b => { t.Hotkey = b.Binding.Clone(); OnBindingChanged(b); };
                var del = new Button { Content = "✕", Padding = new Thickness(0, 4, 0, 4), Margin = new Thickness(8, 0, 0, 0), ToolTip = Lang.T("Vorlage löschen", "Delete template") };
                del.Click += (_, _) =>
                {
                    int idx = _s.Templates.IndexOf(t);
                    _s.Templates.Remove(t);
                    if (_s.DefaultTemplateIndex == idx) _s.DefaultTemplateIndex = -1;
                    else if (_s.DefaultTemplateIndex > idx) _s.DefaultTemplateIndex--;
                    BuildTemplateRows();
                    BuildDefaultTemplateChoice();
                    Validate();
                };

                var state = StateText();
                state.Margin = new Thickness(158, 2, 0, 0);

                Grid.SetColumn(text, 1); Grid.SetColumn(box, 2); Grid.SetColumn(del, 3);
                grid.Children.Add(name); grid.Children.Add(text); grid.Children.Add(box); grid.Children.Add(del);
                var wrap = new StackPanel();
                wrap.Children.Add(grid);
                wrap.Children.Add(state);
                TemplateRows.Children.Add(wrap);
                _templateRows.Add((t, box, state));
                if (old.TryGetValue(t, out var oldBox) && _externallyTaken.TryGetValue(oldBox, out var taken))
                    _externallyTaken[box] = taken;
            }
        }

        private void OnAddTemplate(object sender, RoutedEventArgs e)
        {
            _s.Templates.Add(new PromptTemplate { Name = Lang.T("Neue Vorlage", "New template"), Text = "" });
            BuildTemplateRows();
            BuildDefaultTemplateChoice();
            Validate();
        }

        // ================= Ziel-KI =================

        private void BuildAiTargetChoice()
        {
            AiTargetPanel.Children.Clear();
            void Add(string label, string id)
            {
                var rb = new RadioButton { Content = label, Style = (Style)FindResource("Segment"), GroupName = "aitarget", IsChecked = _s.AiTargetId == id, Margin = new Thickness(0, 0, 4, 4) };
                rb.Checked += (_, _) =>
                {
                    _s.AiTargetId = id;
                    CustomAiPanel.Visibility = id == AiTargets.CustomId ? Visibility.Visible : Visibility.Collapsed;
                    BuildDefaultTemplateChoice();
                };
                AiTargetPanel.Children.Add(rb);
            }
            foreach (var t in AiTargets.Known) Add(t.Name, t.Id);
            Add(Lang.T("Eigene …", "Custom …"), AiTargets.CustomId);

            TxtAiName.Text = _s.CustomAiName;
            TxtAiProcess.Text = _s.CustomAiProcess;
            TxtAiTitle.Text = _s.CustomAiTitle;
            TxtAiUrl.Text = _s.CustomAiUrl;
            TxtAiName.TextChanged += (_, _) => { _s.CustomAiName = TxtAiName.Text; BuildDefaultTemplateChoice(); };
            CustomAiPanel.Visibility = _s.AiTargetId == AiTargets.CustomId ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BuildDefaultTemplateChoice()
        {
            var claudeKey = _actionRows.FirstOrDefault(r => r.Id == Actions.Claude).Box?.Binding;
            var aiName = _s.AiTargetId == AiTargets.CustomId
                ? (string.IsNullOrWhiteSpace(_s.CustomAiName) ? Lang.T("eigene KI", "custom AI") : _s.CustomAiName.Trim())
                : AiTargets.Resolve(_s).Name;
            DefaultTemplateLabel.Text = Lang.T($"Begleittext beim Hotkey „Bereich → direkt an {aiName}“ ({claudeKey}):", $"Prompt for the hotkey “Region → straight to {aiName}” ({claudeKey}):");
            DefaultTemplatePanel.Children.Clear();

            void Add(string label, int idx)
            {
                var rb = new RadioButton { Content = label, Style = (Style)FindResource("Segment"), GroupName = "deftpl", IsChecked = _s.DefaultTemplateIndex == idx, Margin = new Thickness(0, 0, 4, 4) };
                rb.Checked += (_, _) => _s.DefaultTemplateIndex = idx;
                DefaultTemplatePanel.Children.Add(rb);
            }
            Add(Lang.T("ohne", "none"), -1);
            for (int i = 0; i < _s.Templates.Count; i++) Add(_s.Templates[i].Name, i);
        }

        private bool _updateFound;

        private async void OnCheckUpdate(object sender, RoutedEventArgs e)
        {
            if (_updateFound) { App.OpenDownloadPage(); return; }
            BtnUpdate.IsEnabled = false;
            Status.Foreground = (Brush)FindResource("Muted");
            Status.Text = Lang.T("Suche …", "Checking …");
            try
            {
                var found = await App.Instance.SearchUpdate();
                _updateFound = found != null;
                if (_updateFound) BtnUpdate.Content = Lang.T($"Glut {found} herunterladen →", $"Download Glut {found} →");
                Status.Text = _updateFound ? Lang.T($"Glut {found} ist verfügbar, du hast {UpdateCheck.Current}.", $"Glut {found} is available, you have {UpdateCheck.Current}.")
                    : Lang.T($"Glut {UpdateCheck.Current} ist aktuell.", $"Glut {UpdateCheck.Current} is up to date.");
            }
            catch (Exception ex)
            {
                Status.Text = Lang.T("✕ Suche nicht möglich: ", "✕ Could not check: ") + ex.Message;
                Status.Foreground = (Brush)FindResource("Error");
            }
            BtnUpdate.IsEnabled = true;
        }

        private void OnOpenLog(object sender, RoutedEventArgs e)
        {
            if (System.IO.File.Exists(Log.FilePath)) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Log.FilePath}\"") { UseShellExecute = true });
            else Status.Text = Lang.T("Noch keine Fehler aufgezeichnet.", "No errors recorded yet.");
        }

        // ================= Speichern =================

        private void OnPickFolder(object sender, RoutedEventArgs e)
        {
            using var dlg = new WinForms.FolderBrowserDialog { SelectedPath = TxtFolder.Text, Description = Lang.T("Speicherordner für Screenshots", "Folder for saved screenshots"), UseDescriptionForTitle = true };
            if (dlg.ShowDialog() == WinForms.DialogResult.OK) TxtFolder.Text = dlg.SelectedPath;
        }

        internal static List<string> ParseTerms(string text) => text.Split('\r', '\n').Select(t => t.Trim()).Where(t => t != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private void OnCancel(object sender, RoutedEventArgs e) => Close();

        private void OnSave(object sender, RoutedEventArgs e)
        {
            if (!Validate())
            {
                Status.Text = Lang.T("✕ Eine Kombination ist doppelt vergeben.", "✕ A combination is used twice.");
                Status.Foreground = (Brush)FindResource("Error");
                return;
            }

            _s.SensitiveTerms = ParseTerms(TxtTerms.Text);
            if (_s.SensitiveTerms.FirstOrDefault(t => t.Count(char.IsLetterOrDigit) < 2) is { } tooShort)
            {
                Status.Text = Lang.T($"✕ Eigener Begriff „{tooShort}“ ist zu kurz (mindestens 2 Buchstaben oder Ziffern).", $"✕ Custom term “{tooShort}” is too short (at least 2 letters or digits).");
                Status.Foreground = (Brush)FindResource("Error");
                return;
            }

            _s.CustomAiName = TxtAiName.Text.Trim();
            _s.CustomAiProcess = TxtAiProcess.Text.Trim();
            _s.CustomAiTitle = TxtAiTitle.Text.Trim();
            _s.CustomAiUrl = TxtAiUrl.Text.Trim();
            if (_s.AiTargetId == AiTargets.CustomId && string.IsNullOrWhiteSpace(_s.CustomAiName))
            {
                Status.Text = Lang.T("✕ Bitte einen Namen für die eigene KI eingeben.", "✕ Please enter a name for the custom AI.");
                Status.Foreground = (Brush)FindResource("Error");
                return;
            }
            if (_s.AiTargetId == AiTargets.CustomId && _s.CustomAiProcess == "" && _s.CustomAiTitle == "" && _s.CustomAiUrl == "")
            {
                Status.Text = Lang.T("✕ Für die eigene KI mindestens Prozess, Stichwort oder Web-Adresse angeben.", "✕ Enter at least a process, keyword or web address for the custom AI.");
                Status.Foreground = (Brush)FindResource("Error");
                return;
            }
            if (_s.CustomAiUrl != "" && !_s.CustomAiUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                _s.CustomAiUrl = "https://" + _s.CustomAiUrl;

            foreach (var row in _actionRows) _s.Hotkeys[row.Id] = row.Box.Binding.Clone();
            _s.CheckSensitiveBeforeSend = ChkSensitive.IsChecked == true;
            _s.RestoreClipboard = ChkRestore.IsChecked == true;
            _s.AllowMcp = ChkMcp.IsChecked == true;
            _s.AllowMcpHistory = ChkMcpHistory.IsChecked == true;
            _s.HistorySize = Hist1.IsChecked == true ? 1 : Hist5.IsChecked == true ? 5 : Hist20.IsChecked == true ? 20 : 10;
            try { Autostart.Set(ChkAutostart.IsChecked == true); }
            catch (Exception ex) { Toast.Show(Lang.T("Autostart", "Start with Windows"), ex.Message, ToastKind.Error, 6); }
            try { StartMenu.Set(ChkStartMenu.IsChecked == true); }
            catch (Exception ex) { Toast.Show(Lang.T("Startmenü", "Start menu"), ex.Message, ToastKind.Error, 6); }
            _s.CheckForUpdates = ChkUpdates.IsChecked == true;
            _s.DelaySeconds = Delay10.IsChecked == true ? 10 : Delay5.IsChecked == true ? 5 : 3;
            _s.SaveFolder = string.IsNullOrWhiteSpace(TxtFolder.Text) ? new AppSettings().SaveFolder : TxtFolder.Text.Trim();
            _s.Format = ChosenFormat;
            _s.FileNamePattern = FileNames.ToSetting(TxtFileName.Text);

            _s.Language = LangDe.IsChecked == true ? Lang.De : LangEn.IsChecked == true ? Lang.En : Lang.Auto;
            if (Lang.Resolve(_s.Language) != Lang.IsEnglish) _s.TranslateTemplates(Lang.Resolve(_s.Language));

            var failed = App.Instance.ApplySettings(_s.Clone());
            if (failed.Count > 0)
            {
                Status.Text = Lang.T("Gespeichert, aber belegt: ", "Saved, but already in use: ") + string.Join(", ", failed);
                Status.Foreground = (Brush)FindResource("Error");
                foreach (var row in _actionRows) _externallyTaken[row.Box] = App.Instance.FailedHotkeys.Contains(row.Id);
                Validate();
                return;
            }
            Toast.Show(Lang.T("Einstellungen gespeichert", "Settings saved"), Lang.T("Neue Hotkeys sind ab sofort aktiv.", "New hotkeys are active now."), ToastKind.Success);
            Close();
        }
    }
}
