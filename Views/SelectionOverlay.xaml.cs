using System;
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
    /// Vollbild-Overlay über alle Monitore mit eingefrorenem Bildschirm.
    /// Der Nutzer zieht einen Bereich auf; Ergebnis in Bildpixeln.
    /// </summary>
    public partial class SelectionOverlay : Window
    {
        private readonly ScreenShot _shot;
        private readonly TaskCompletionSource<Int32Rect?> _tcs = new();
        private double _scale = 1;   // physische Pixel pro WPF-Einheit
        private Point? _start;       // in Bildpixeln
        private bool _done;
        private readonly bool _requestedByAi; // Anfrage kam von außen, das Fenster kann mitten beim Tippen aufgehen

        private SelectionOverlay(ScreenShot shot, string hint, bool requestedByAi)
        {
            InitializeComponent();
            _requestedByAi = requestedByAi;
            _shot = shot;
            Shot.Source = shot.Image;
            HintText.Text = hint;

            SourceInitialized += OnSourceInitialized;
            Loaded += (_, _) =>
            {
                // Bei Anfragen von Claude ist Glut nicht im Vordergrund → Fenster aktiv nach vorn holen, damit Esc ankommt
                if (!Activate()) ClaudeSender.Activate(new WindowInteropHelper(this).Handle);
                Focus(); Keyboard.Focus(this); UpdateCursor(Mouse.GetPosition(Root));
            };
            MouseLeftButtonDown += OnDown;
            MouseMove += (_, e) => UpdateCursor(e.GetPosition(Root));
            MouseLeftButtonUp += OnUp;
            MouseRightButtonUp += (_, _) => Finish(null);
            KeyDown += OnKey;
            Deactivated += (_, _) => { if (!_done) Activate(); };
            Closed += (_, _) => _tcs.TrySetResult(null);
        }

        public static Task<Int32Rect?> SelectAsync(ScreenShot shot, string hint, bool requestedByAi = false)
        {
            var w = new SelectionOverlay(shot, hint, requestedByAi);
            w.Show();
            return w._tcs.Task;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // DPI-Wechsel ignorieren: das Fenster spannt über alle Monitore und soll seine Größe behalten
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x02E0 /* WM_DPICHANGED */) handled = true;
                return IntPtr.Zero;
            });
            // Größen zuerst setzen: SetWindowPos zeigt das Fenster an, und ein Mausereignis
            // darf dann keine noch ungesetzte Breite (NaN) vorfinden
            _scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            if (double.IsNaN(_scale) || _scale <= 0) _scale = 1;
            double w = _shot.Image.PixelWidth / _scale, h = _shot.Image.PixelHeight / _scale;
            Shot.Width = w; Shot.Height = h;
            Root.Width = w; Root.Height = h;
            DimAll.Rect = new Rect(0, 0, w, h);
            DimHole.Rect = Rect.Empty;

            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, _shot.Left, _shot.Top,
                _shot.Image.PixelWidth, _shot.Image.PixelHeight, Native.SWP_SHOWWINDOW);

            // Hinweis mittig oben auf dem Monitor unter dem Mauszeiger
            var mon = ScreenCapture.MonitorUnderCursor();
            Hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(Hint, (mon.X - _shot.Left + mon.Width / 2.0) / _scale - Hint.DesiredSize.Width / 2);
            Canvas.SetTop(Hint, (mon.Y - _shot.Top) / _scale + 24);
        }

        private Point ToPx(Point dip) => new(
            Math.Clamp(Math.Round(dip.X * _scale), 0, _shot.Image.PixelWidth),
            Math.Clamp(Math.Round(dip.Y * _scale), 0, _shot.Image.PixelHeight));

        private Point ToDip(Point px) => new(px.X / _scale, px.Y / _scale);

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _start = ToPx(e.GetPosition(Root));
            CaptureMouse();
            Hint.Visibility = Visibility.Collapsed;
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (_start == null) return;
            ReleaseMouseCapture();
            var r = CurrentRect(ToPx(e.GetPosition(Root)));
            _start = null;
            if (r.Width < 4 || r.Height < 4) { Sel.Visibility = Visibility.Collapsed; DimHole.Rect = Rect.Empty; return; }
            Finish(r);
        }

        private Int32Rect CurrentRect(Point end)
        {
            var s = _start.Value;
            int x = (int)Math.Min(s.X, end.X), y = (int)Math.Min(s.Y, end.Y);
            return new Int32Rect(x, y, (int)Math.Abs(end.X - s.X), (int)Math.Abs(end.Y - s.Y));
        }

        private void UpdateCursor(Point dip)
        {
            // Vor dem vollständigen Aufbau des Fensters (oder bei ungültiger Mausposition) nichts zeichnen
            if (double.IsNaN(Root.Width) || double.IsNaN(Root.Height) || double.IsNaN(dip.X) || double.IsNaN(dip.Y)) return;
            var px = ToPx(dip);
            CrossH.X1 = 0; CrossH.X2 = Root.Width; CrossH.Y1 = CrossH.Y2 = dip.Y;
            CrossV.Y1 = 0; CrossV.Y2 = Root.Height; CrossV.X1 = CrossV.X2 = dip.X;

            string text;
            if (_start != null)
            {
                var r = CurrentRect(px);
                var tl = ToDip(new Point(r.X, r.Y));
                var size = new Size(r.Width / _scale, r.Height / _scale);
                Canvas.SetLeft(Sel, tl.X); Canvas.SetTop(Sel, tl.Y);
                Sel.Width = size.Width; Sel.Height = size.Height;
                Sel.Visibility = Visibility.Visible;
                DimHole.Rect = new Rect(tl, size);
                text = $"{r.Width} × {r.Height}  @ {r.X + _shot.Left},{r.Y + _shot.Top}";
            }
            else
            {
                text = $"{px.X + _shot.Left},{px.Y + _shot.Top}";
            }

            InfoText.Text = text;
            Info.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double ix = dip.X + 16, iy = dip.Y + 20;
            if (ix + Info.DesiredSize.Width > Root.Width) ix = dip.X - Info.DesiredSize.Width - 12;
            if (iy + Info.DesiredSize.Height > Root.Height) iy = dip.Y - Info.DesiredSize.Height - 12;
            Canvas.SetLeft(Info, ix); Canvas.SetTop(Info, iy);
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Finish(null);
            // Eingabe ohne Auswahl = ganzer Monitor unter dem Mauszeiger
            else if (ConfirmsWholeMonitor(e.Key, Keyboard.Modifiers, _requestedByAi))
            {
                var m = ScreenCapture.MonitorUnderCursor();
                Finish(new Int32Rect(m.X - _shot.Left, m.Y - _shot.Top, m.Width, m.Height));
            }
        }

        /// <summary>Bei Anfragen einer KI nur Strg+Eingabe, damit Tippen nicht versehentlich den Bildschirm freigibt.</summary>
        internal static bool ConfirmsWholeMonitor(Key key, ModifierKeys modifiers, bool requestedByAi) =>
            requestedByAi ? key == Key.Enter && modifiers == ModifierKeys.Control : key is Key.Enter or Key.Space;

        private void Finish(Int32Rect? r)
        {
            if (_done) return;
            _done = true;
            _tcs.TrySetResult(r);
            Close();
        }
    }
}
