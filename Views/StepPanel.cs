using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>
    /// Bedienfeld des Schritt-Rekorders. Solange es zu sehen ist, wird aufgenommen (oder es zeigt „Pause“).
    /// Es stiehlt keinen Fokus und ist auf den Bildern nicht zu sehen.
    /// </summary>
    public class StepPanel : Window
    {
        private readonly StepRecorder _recorder;
        private readonly TextBlock _status, _last;
        private readonly Button _pause, _undo;
        private readonly TaskCompletionSource<bool> _done = new();

        internal StepPanel(StepRecorder recorder)
        {
            _recorder = recorder;
            Title = Lang.T("Glut – Schritt-Rekorder", "Glut – step recorder");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = R<Brush>("Bar");
            Foreground = R<Brush>("Text");
            FontFamily = R<FontFamily>("Ui");
            FontSize = 13;

            Button Make(string text, Action click, string style = null)
            {
                var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0), Focusable = false };
                if (style != null) b.Style = R<Style>(style);
                b.Click += (_, _) => click();
                return b;
            }
            _status = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) };
            _last = new TextBlock { Width = 390, Height = 38, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = R<Brush>("Muted"), Margin = new Thickness(0, 2, 0, 10) };
            _pause = Make("Pause", TogglePause);
            _undo = Make(Lang.T("Letzten löschen", "Delete last"), _recorder.RemoveLast);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Make(Lang.T("Fertig", "Done"), Finish, "AccentButton"));
            buttons.Children.Add(_pause);
            buttons.Children.Add(_undo);
            buttons.Children.Add(Make(Lang.T("Verwerfen", "Discard"), Discard));
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = Lang.T("// Schritt-Rekorder", "// Step recorder"), FontFamily = R<FontFamily>("Mono"), FontSize = 12, Foreground = R<Brush>("Accent") });
            stack.Children.Add(_status);
            stack.Children.Add(_last);
            stack.Children.Add(buttons);
            Content = new Border { Background = Brushes.Transparent, BorderBrush = R<Brush>("Accent"), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(14, 10, 14, 12), Child = stack, ToolTip = Lang.T("Zum Verschieben ziehen", "Drag to move") };

            MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            SourceInitialized += (_, _) => ScrollPanel.MakePassive(this, clickThrough: false);
            _recorder.Changed += ShowState;
            Closed += (_, _) => { _recorder.Changed -= ShowState; _done.TrySetResult(false); };
            ShowState();
        }

        private static T R<T>(string key) => (T)Application.Current.Resources[key];

        /// <summary>Nimmt auf, bis der Nutzer fertig ist. null = verworfen.</summary>
        internal async Task<List<GuideStep>> RunAsync()
        {
            try
            {
                Open();
                _recorder.Start();
                bool keep = await _done.Task;
                var steps = await _recorder.StopAsync();
                return keep ? steps : null;
            }
            finally
            {
                _recorder.Dispose();
                Close();
            }
        }

        public void Finish() => _done.TrySetResult(true);

        private void Discard()
        {
            bool was = _recorder.Paused;
            if (_recorder.Steps.Count > 0)
            {
                _recorder.Paused = true;
                var answer = MessageBox.Show(this, Lang.T($"Alle {_recorder.Steps.Count} Schritte verwerfen?", $"Discard all {_recorder.Steps.Count} steps?"), "Glut", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                _recorder.Paused = was;
                if (answer != MessageBoxResult.Yes) return;
            }
            _done.TrySetResult(false);
        }

        internal void TogglePause()
        {
            _recorder.Paused = !_recorder.Paused;
            ShowState();
        }

        private void ShowState()
        {
            int n = _recorder.Steps.Count;
            string count = n == 1 ? Lang.T("1 Schritt", "1 step") : Lang.T($"{n} Schritte", $"{n} steps");
            _pause.Content = _recorder.Paused ? Lang.T("Weiter", "Resume") : "Pause";
            _undo.IsEnabled = n > 0;
            _status.Text = _recorder.IsFull ? Lang.T($"● Voll: {count}", $"● Full: {count}")
                : _recorder.Paused ? Lang.T($"❚❚ Pause: {count}", $"❚❚ Paused: {count}") : Lang.T($"● Nimmt auf: {count}", $"● Recording: {count}");
            _status.Foreground = R<Brush>(_recorder.Paused || _recorder.IsFull ? "AccentLight" : "Error");
            _last.Text = n > 0 ? _recorder.Steps[^1].Text
                : Lang.T("Jeder Klick wird ein Bild. Tasten zeichnet Glut nicht auf, aber was auf dem Bildschirm steht, ist zu sehen.", "Every click becomes an image. Glut does not record keys, but whatever is on screen is visible.");
        }

        /// <summary>Unten rechts auf dem Monitor mit der Maus, über der Taskleiste.</summary>
        private void Open()
        {
            var mon = ScreenCapture.MonitorUnderCursor();
            Left = 0; Top = 0;
            Show();
            var hwnd = new WindowInteropHelper(this).Handle;
            for (int i = 0; i < 2; i++) // zweimal: andere Skalierung auf dem Zielmonitor ändert die Größe
            {
                UpdateLayout();
                Native.GetWindowRect(hwnd, out var r);
                int margin = (int)(24 * VisualTreeHelper.GetDpi(this).DpiScaleX);
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, mon.X + mon.Width - (r.Right - r.Left) - margin, mon.Y + mon.Height - (r.Bottom - r.Top) - margin * 3, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }
    }
}
