using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>Erscheint einmal beim allerersten Start. Alles ist freiwillig, vorausgewählt ist nichts davon.</summary>
    public partial class WelcomeWindow : Window
    {
        private readonly AppSettings _s;
        private bool _applied;

        public WelcomeWindow(IReadOnlyCollection<string> takenHotkeys)
        {
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
            // Auch über das X geschlossen gilt als gesehen; im Selbsttest bleibt die echte Einstellungsdatei unberührt
            Closed += (_, _) => { if (!_applied && !App.Instance.SuppressPrompts) App.Instance.Settings.Save(); };
            _s = App.Instance.Settings.Clone();

            foreach (var id in new[] { Actions.Region, Actions.Claude, Actions.Scroll, Actions.History })
            {
                if (!_s.Hotkeys.TryGetValue(id, out var hotkey) || hotkey.IsEmpty) continue;
                int row = HotkeyGrid.RowDefinitions.Count;
                HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var key = new TextBlock { Text = hotkey.ToString(), FontFamily = (FontFamily)FindResource("Mono"), Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(0, 3, 0, 3) };
                var label = new TextBlock { Text = Actions.Label(id), Margin = new Thickness(0, 3, 0, 3) };
                Grid.SetRow(key, row); Grid.SetRow(label, row); Grid.SetColumn(label, 1);
                HotkeyGrid.Children.Add(key); HotkeyGrid.Children.Add(label);
            }
            if (takenHotkeys.Count > 0)
            {
                TakenText.Text = Lang.T("Schon von einem anderen Programm belegt: ", "Already used by another app: ") + string.Join(", ", takenHotkeys)
                    + Lang.T(". In den Einstellungen kannst du andere wählen.", ". You can choose others in the settings.");
                TakenText.Visibility = Visibility.Visible;
            }

            foreach (var t in AiTargets.Known)
            {
                var rb = new RadioButton { Content = t.Name, Style = (Style)FindResource("Segment"), GroupName = "welcomeai", IsChecked = _s.AiTargetId == t.Id, Margin = new Thickness(0, 0, 4, 4) };
                rb.Checked += (_, _) => _s.AiTargetId = t.Id;
                AiPanel.Children.Add(rb);
            }

            ChkAutostart.IsChecked = Autostart.IsEnabled();
            ChkStartMenu.IsChecked = StartMenu.IsEnabled();
            ChkUpdates.IsChecked = _s.CheckForUpdates;
        }

        /// <summary>Übernimmt die Auswahl. Das Speichern sorgt auch dafür, dass das Fenster nicht noch einmal erscheint.</summary>
        private void Apply()
        {
            _applied = true;
            try
            {
                Autostart.Set(ChkAutostart.IsChecked == true);
                StartMenu.Set(ChkStartMenu.IsChecked == true);
            }
            catch (Exception ex)
            {
                Log.Error("Willkommen", ex);
                Toast.Show(Lang.T("Nicht alles übernommen", "Not everything was applied"), ex.Message, ToastKind.Error, 8);
            }
            _s.CheckForUpdates = ChkUpdates.IsChecked == true;
            App.Instance.ApplySettings(_s);
        }

        private void OnDone(object sender, RoutedEventArgs e) { Apply(); Close(); }

        private async void OnFirstShot(object sender, RoutedEventArgs e)
        {
            Apply();
            Close();
            await System.Threading.Tasks.Task.Delay(250); // das Fenster soll nicht mit aufs Bild
            await App.Instance.RunAction(Actions.Region);
        }
    }
}
