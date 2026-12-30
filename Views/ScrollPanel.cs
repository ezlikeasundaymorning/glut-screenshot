using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>
    /// Bedienfeld der Scrollaufnahme. Der Nutzer scrollt selbst, Glut nimmt den Bereich laufend auf und setzt ihn zusammen.
    /// Bedienfeld und Rahmen stehlen keinen Fokus und sind auf der Aufnahme nicht zu sehen.
    /// </summary>
    public class ScrollPanel : Window
    {
        private readonly Int32Rect _area; // physische Bildschirmpixel
        private readonly ScrollStitcher _stitcher = new();
        private readonly TextBlock _status;
        private Window _frame;
        private bool _finished, _cancelled;

        internal ScrollPanel(Int32Rect area)
        {
            _area = area;
            Title = Lang.T("Glut – Scrollaufnahme", "Glut – scrolling capture");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Background = R<Brush>("Bar");
            Foreground = R<Brush>("Text");
            FontFamily = R<FontFamily>("Ui");
            FontSize = 13;

            _status = new TextBlock { Width = 330, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10), MinHeight = 36 };
            var done = new Button { Content = Lang.T("Fertig", "Done"), Style = R<Style>("AccentButton"), Margin = new Thickness(0, 0, 6, 0), Focusable = false };
            done.Click += (_, _) => Finish();
            var cancel = new Button { Content = Lang.T("Abbrechen (Esc)", "Cancel (Esc)"), Focusable = false };
            cancel.Click += (_, _) => Cancel();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(done);
            buttons.Children.Add(cancel);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = Lang.T("// Scrollaufnahme", "// Scrolling capture"), FontFamily = R<FontFamily>("Mono"), FontSize = 12, Foreground = R<Brush>("Accent") });
            stack.Children.Add(_status);
            stack.Children.Add(buttons);
            Content = new Border { BorderBrush = R<Brush>("Accent"), BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(14, 10, 14, 12), Child = stack };

            SourceInitialized += (_, _) => MakePassive(this, clickThrough: false);
            ShowStep(ScrollStep.First);
        }

        private static T R<T>(string key) => (T)Application.Current.Resources[key];

        /// <summary>Nimmt auf, bis der Nutzer fertig ist. null = abgebrochen.</summary>
        public async Task<BitmapSource> RunAsync()
        {
            try
            {
                Open();
                await Task.Delay(200); // die Auswahl muss vom Bildschirm verschwunden sein
                while (!_finished && !_cancelled)
                {
                    var step = await Grab();
                    ShowStep(step);
                    if (step == ScrollStep.Full) break;
                    await Task.Delay(60);
                }
                if (_cancelled) return null;
                // Was seit der letzten Aufnahme dazukam; eine unsichere Aufnahme braucht noch eine Bestätigung
                for (int i = 0; _finished && i < 4 && await Grab() == ScrollStep.Unsure; i++) await Task.Delay(60);
                return await Task.Run(_stitcher.Build);
            }
            finally
            {
                _frame?.Close();
                Close();
            }
        }

        private Task<ScrollStep> Grab() => Task.Run(() => _stitcher.Add(ScreenCapture.CaptureRect(_area.X, _area.Y, _area.Width, _area.Height)));

        public void Finish() => _finished = true;
        public void Cancel() => _cancelled = true;
        internal int CapturedHeight => _stitcher.Height;

        private void ShowStep(ScrollStep step)
        {
            _status.Text = step switch
            {
                ScrollStep.Lost => Lang.T($"Kein Anschluss gefunden. Scrolle ein Stück zurück und dann langsamer weiter. ({_stitcher.Height} px)", $"Lost track. Scroll back a little, then continue more slowly. ({_stitcher.Height} px)"),
                ScrollStep.Full => Lang.T("Größte Länge erreicht.", "Maximum length reached."),
                ScrollStep.First when _stitcher.Height == 0 => Lang.T("Scrolle jetzt langsam nach unten.", "Now scroll down slowly."),
                _ => Lang.T($"Langsam nach unten scrollen, dann „Fertig“. Bisher {_stitcher.Height} px hoch.", $"Scroll down slowly, then “Done”. {_stitcher.Height} px so far.")
            };
            _status.Foreground = R<Brush>(step == ScrollStep.Lost ? "Error" : "Text");
        }

        private void Open()
        {
            _frame = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true, IsHitTestVisible = false, WindowStartupLocation = WindowStartupLocation.Manual, Width = 10, Height = 10,
                Content = new Border { BorderBrush = R<Brush>("Accent"), BorderThickness = new Thickness(2) }
            };
            _frame.SourceInitialized += (_, _) => MakePassive(_frame, clickThrough: true);
            _frame.Show();
            const int gap = 4;
            Native.SetWindowPos(new WindowInteropHelper(_frame).Handle, Native.HWND_TOPMOST, _area.X - gap, _area.Y - gap, _area.Width + 2 * gap, _area.Height + 2 * gap, Native.SWP_NOACTIVATE);

            WindowStartupLocation = WindowStartupLocation.Manual;
            var mon = ScreenCapture.MonitorAt(_area.X + _area.Width / 2, _area.Y + _area.Height / 2);
            Left = 0; Top = 0;
            Show();
            var hwnd = new WindowInteropHelper(this).Handle;
            // Zweimal: auf einem Monitor mit anderer Skalierung ändert sich beim ersten Mal die Größe
            for (int i = 0; i < 2; i++)
            {
                UpdateLayout();
                Native.GetWindowRect(hwnd, out var r);
                var p = PlaceBeside(_area, mon, r.Right - r.Left, r.Bottom - r.Top);
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, (int)p.X, (int)p.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        /// <summary>Platz neben dem Bereich; wenn keiner da ist, unten rechts darin (auf der Aufnahme unsichtbar).</summary>
        internal static Point PlaceBeside(Int32Rect area, Int32Rect mon, int w, int h)
        {
            const int gap = 12;
            int right = area.X + area.Width, bottom = area.Y + area.Height, monRight = mon.X + mon.Width, monBottom = mon.Y + mon.Height;
            double x = Math.Clamp(area.X, mon.X, Math.Max(mon.X, monRight - w)), y = Math.Clamp(area.Y, mon.Y, Math.Max(mon.Y, monBottom - h));
            if (right + gap + w <= monRight) return new Point(right + gap, y);
            if (area.X - gap - w >= mon.X) return new Point(area.X - gap - w, y);
            if (bottom + gap + h <= monBottom) return new Point(x, bottom + gap);
            if (area.Y - gap - h >= mon.Y) return new Point(x, area.Y - gap - h);
            return new Point(Math.Min(right, monRight) - w - 40, Math.Min(bottom, monBottom) - h - 40);
        }

        internal static void MakePassive(Window w, bool clickThrough)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            int style = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            if (clickThrough) style |= Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, style);
            Native.SetWindowDisplayAffinity(hwnd, Native.WDA_EXCLUDEFROMCAPTURE);
        }
    }
}
