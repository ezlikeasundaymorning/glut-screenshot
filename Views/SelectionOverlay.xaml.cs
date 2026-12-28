using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>
    /// Vollbild-Overlay über alle Monitore mit eingefrorenem Bildschirm.
    /// Der Nutzer zieht einen Bereich auf oder klickt ein Fenster an; Ergebnis in Bildpixeln.
    /// </summary>
    public partial class SelectionOverlay : Window
    {
        private readonly ScreenShot _shot;
        private readonly TaskCompletionSource<Int32Rect?> _tcs = new();
        private double _scale = 1;   // physische Pixel pro WPF-Einheit
        private Point? _start;       // in Bildpixeln
        private const int LoupePixels = 21; // ungerade, damit ein Pixel genau in der Mitte liegt
        private ImageBrush _loupe;
        /// <summary>Zuletzt aufgenommener Bereich in Bildschirmpixeln; bleibt nur, solange Glut läuft.</summary>
        internal static Int32Rect? LastArea;
        private Int32Rect? _adjust;     // gesetzt = der Bereich steht und wird nur noch angepasst
        private Grip _grip;             // was beim Anpassen gerade gezogen wird
        private Int32Rect _gripFrom;
        private bool _done;
        private readonly bool _requestedByAi; // Anfrage kam von außen, das Fenster kann mitten beim Tippen aufgehen

        private SelectionOverlay(ScreenShot shot, string hint, bool requestedByAi)
        {
            InitializeComponent();
            _requestedByAi = requestedByAi;
            _shot = shot;
            Shot.Source = shot.Image;
            HintText.Text = hint == "" ? "" : hint + "\n" + Lang.T("Umschalt beim Loslassen halten = nachjustieren", "Hold Shift while releasing = fine-tune")
                + (!requestedByAi && LastInImage(shot) != null ? Lang.T("  ·  L = letzter Bereich", "  ·  L = last region") : "")
                + (!requestedByAi ? Lang.T("  ·  C = Farbe kopieren", "  ·  C = copy color") : "");
            _loupe = new ImageBrush(shot.Image) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(_loupe, BitmapScalingMode.NearestNeighbor);
            RenderOptions.SetBitmapScalingMode(Loupe, BitmapScalingMode.NearestNeighbor);
            Loupe.Fill = _loupe;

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
            SizeRoot();

            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, _shot.Left, _shot.Top,
                _shot.Image.PixelWidth, _shot.Image.PixelHeight, Native.SWP_SHOWWINDOW);

            PlaceHint();
        }

        /// <summary>Hinweis mittig oben auf dem Monitor unter dem Mauszeiger.</summary>
        private void PlaceHint()
        {
            var mon = ScreenCapture.MonitorUnderCursor();
            Hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(Hint, (mon.X - _shot.Left + mon.Width / 2.0) / _scale - Hint.DesiredSize.Width / 2);
            Canvas.SetTop(Hint, (mon.Y - _shot.Top) / _scale + 24);
        }

        private void SizeRoot()
        {
            double w = _shot.Image.PixelWidth / _scale, h = _shot.Image.PixelHeight / _scale;
            Shot.Width = w; Shot.Height = h;
            Root.Width = w; Root.Height = h;
            DimAll.Rect = new Rect(0, 0, w, h);
            DimHole.Rect = Rect.Empty;
        }

        /// <summary>Für den Selbsttest: zeichnet die Auswahl mit dem Mauszeiger an einer Stelle, ohne ein Fenster zu öffnen.</summary>
        internal static BitmapSource RenderPreview(ScreenShot shot, Point px, Int32Rect? adjust = null)
        {
            var o = new SelectionOverlay(shot, "", false);
            o.SizeRoot();
            o.Hint.Visibility = Visibility.Collapsed;
            if (adjust is { } a) { o._adjust = a; o.ShowSelection(a); }
            o.UpdateCursor(px);
            var size = new Size(o.Root.Width, o.Root.Height);
            o.Root.Measure(size); o.Root.Arrange(new Rect(size)); o.Root.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(o.Root);
            rtb.Freeze();
            o.Close();
            return rtb;
        }

        /// <summary>Vorderstes Fenster an einer Stelle (Liste ist von vorn nach hinten sortiert).</summary>
        internal static Int32Rect? WindowAt(IReadOnlyList<Int32Rect> windows, Point px)
        {
            foreach (var w in windows)
                if (px.X >= w.X && px.Y >= w.Y && px.X < w.X + w.Width && px.Y < w.Y + w.Height) return w;
            return null;
        }

        /// <summary>Bei Anfragen einer KI nur Strg+Klick, damit ein Klick beim Arbeiten nicht versehentlich ein Fenster freigibt.</summary>
        internal static bool ClickTakesWindow(ModifierKeys modifiers, bool requestedByAi) =>
            !requestedByAi || modifiers == ModifierKeys.Control;

        private void ShowSelection(Int32Rect r)
        {
            var tl = ToDip(new Point(r.X, r.Y));
            var size = new Size(r.Width / _scale, r.Height / _scale);
            Canvas.SetLeft(Sel, tl.X); Canvas.SetTop(Sel, tl.Y);
            Sel.Width = size.Width; Sel.Height = size.Height;
            Sel.Visibility = Visibility.Visible;
            DimHole.Rect = new Rect(tl, size);
            Handles.Data = null;
            if (_adjust == null) return;
            var g = new GeometryGroup();
            foreach (var fx in new[] { 0, 0.5, 1 })
                foreach (var fy in new[] { 0, 0.5, 1 })
                    if (fx != 0.5 || fy != 0.5) g.Children.Add(new RectangleGeometry(new Rect(tl.X + fx * size.Width - 4, tl.Y + fy * size.Height - 4, 8, 8)));
            Handles.Data = g;
        }

        // ================= Nachjustieren =================

        [Flags]
        internal enum Grip { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8, Move = 16 }

        /// <summary>Welche Kante oder Ecke liegt unter dem Mauszeiger? Innen = verschieben, außen = neu aufziehen.</summary>
        internal static Grip GripAt(Int32Rect r, Point p, double tolerance)
        {
            if (p.X < r.X - tolerance || p.Y < r.Y - tolerance || p.X > r.X + r.Width + tolerance || p.Y > r.Y + r.Height + tolerance) return Grip.None;
            double left = Math.Abs(p.X - r.X), right = Math.Abs(p.X - r.X - r.Width), top = Math.Abs(p.Y - r.Y), bottom = Math.Abs(p.Y - r.Y - r.Height);
            var g = Grip.None;
            if (Math.Min(left, right) <= tolerance) g |= left < right ? Grip.Left : Grip.Right;
            if (Math.Min(top, bottom) <= tolerance) g |= top < bottom ? Grip.Top : Grip.Bottom;
            return g == Grip.None ? Grip.Move : g;
        }

        /// <summary>Verschiebt den Bereich oder einzelne Kanten; bleibt im Bild und mindestens 4 Pixel groß.</summary>
        internal static Int32Rect Adjusted(Int32Rect r, Grip g, int dx, int dy, int imageW, int imageH)
        {
            if (g == Grip.Move)
                return new Int32Rect(Math.Clamp(r.X + dx, 0, imageW - r.Width), Math.Clamp(r.Y + dy, 0, imageH - r.Height), r.Width, r.Height);
            const int min = 4;
            int x0 = r.X, y0 = r.Y, x1 = r.X + r.Width, y1 = r.Y + r.Height;
            if (g.HasFlag(Grip.Left)) x0 = Math.Clamp(x0 + dx, 0, x1 - min);
            if (g.HasFlag(Grip.Right)) x1 = Math.Clamp(x1 + dx, x0 + min, imageW);
            if (g.HasFlag(Grip.Top)) y0 = Math.Clamp(y0 + dy, 0, y1 - min);
            if (g.HasFlag(Grip.Bottom)) y1 = Math.Clamp(y1 + dy, y0 + min, imageH);
            return new Int32Rect(x0, y0, x1 - x0, y1 - y0);
        }

        /// <summary>Übernimmt den Bereich sofort oder hält ihn mit gedrückter Umschalttaste zum Anpassen fest.</summary>
        private void TakeOrAdjust(Int32Rect r)
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || r.Width < 4 || r.Height < 4) { Finish(r); return; }
            _adjust = r;
            HintText.Text = Lang.T("Kanten ziehen  ·  Pfeiltasten = verschieben  ·  Umschalt+Pfeile = Größe  ·  mit Strg 10 Pixel\nEingabe oder Doppelklick = aufnehmen  ·  Esc = abbrechen",
                "Drag the edges  ·  arrow keys = move  ·  Shift+arrows = size  ·  with Ctrl 10 pixels\nEnter or double-click = capture  ·  Esc = cancel");
            PlaceHint();
            Hint.Visibility = Visibility.Visible;
            ShowSelection(r);
            UpdateCursor(Mouse.GetPosition(Root));
        }

        private Grip GripUnder(Point px) => GripAt(_adjust.Value, px, 7 * _scale);

        private static Cursor CursorFor(Grip g) => g switch
        {
            Grip.Move => Cursors.SizeAll,
            Grip.Left or Grip.Right => Cursors.SizeWE,
            Grip.Top or Grip.Bottom => Cursors.SizeNS,
            Grip.Left | Grip.Top or Grip.Right | Grip.Bottom => Cursors.SizeNWSE,
            Grip.Right | Grip.Top or Grip.Left | Grip.Bottom => Cursors.SizeNESW,
            _ => Cursors.Cross
        };

        private bool Nudge(Key key)
        {
            var (dx, dy) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if (dx == 0 && dy == 0) return false;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 10 : 1;
            var grip = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Grip.Right | Grip.Bottom : Grip.Move;
            _adjust = Adjusted(_adjust.Value, grip, dx * step, dy * step, _shot.Image.PixelWidth, _shot.Image.PixelHeight);
            UpdateCursor(Mouse.GetPosition(Root));
            return true;
        }

        private Point ToPx(Point dip) => new(
            Math.Clamp(Math.Round(dip.X * _scale), 0, _shot.Image.PixelWidth),
            Math.Clamp(Math.Round(dip.Y * _scale), 0, _shot.Image.PixelHeight));

        private Point ToDip(Point px) => new(px.X / _scale, px.Y / _scale);

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            var px = ToPx(e.GetPosition(Root));
            if (_adjust is { } area)
            {
                _grip = GripUnder(px);
                if (_grip == Grip.Move && e.ClickCount == 2) { Finish(area); return; }
                _gripFrom = area;
                if (_grip == Grip.None) { _adjust = null; Handles.Data = null; } // daneben geklickt → neu aufziehen
            }
            _start = px;
            CaptureMouse();
            Hint.Visibility = Visibility.Collapsed;
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (_start == null) return;
            ReleaseMouseCapture();
            var end = ToPx(e.GetPosition(Root));
            if (_adjust != null) { UpdateCursor(e.GetPosition(Root)); _start = null; _grip = Grip.None; return; }
            var r = CurrentRect(end);
            _start = null;
            if (r.Width < 4 && r.Height < 4 && ClickTakesWindow(Keyboard.Modifiers, _requestedByAi) && WindowAt(_shot.Windows, end) is { } window)
            {
                TakeOrAdjust(window);
                return;
            }
            if (r.Width < 4 || r.Height < 4) { UpdateCursor(e.GetPosition(Root)); return; }
            TakeOrAdjust(r);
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
            CrossH.Visibility = CrossV.Visibility = _adjust == null ? Visibility.Visible : Visibility.Collapsed;
            if (_adjust != null)
            {
                if (_start is { } from) _adjust = Adjusted(_gripFrom, _grip, (int)(px.X - from.X), (int)(px.Y - from.Y), _shot.Image.PixelWidth, _shot.Image.PixelHeight);
                Cursor = CursorFor(_start == null ? GripUnder(px) : _grip);
                var a = _adjust.Value;
                ShowSelection(a);
                text = $"{a.Width} × {a.Height}  @ {a.X + _shot.Left},{a.Y + _shot.Top}";
            }
            else if (_start != null)
            {
                var r = CurrentRect(px);
                ShowSelection(r);
                text = $"{r.Width} × {r.Height}  @ {r.X + _shot.Left},{r.Y + _shot.Top}";
            }
            else
            {
                text = $"{px.X + _shot.Left},{px.Y + _shot.Top}";
                if (WindowAt(_shot.Windows, px) is { } window)
                {
                    ShowSelection(window);
                    text += $"  ·  {Lang.T("Fenster", "window")} {window.Width} × {window.Height}";
                }
                else { Sel.Visibility = Visibility.Collapsed; DimHole.Rect = Rect.Empty; }
            }

            // Bildpixel unter dem Mauszeiger in der Mitte der Lupe; außerhalb des Bildes bleibt sie schwarz
            _loupe.Viewbox = new Rect(px.X - LoupePixels / 2, px.Y - LoupePixels / 2, LoupePixels, LoupePixels);

            _color = _start == null && _adjust == null ? ColorAt(_shot.Image, px) : null;
            ColorRow.Visibility = _color == null ? Visibility.Collapsed : Visibility.Visible;
            if (_color is { } c)
            {
                ColorSwatch.Background = new SolidColorBrush(c);
                ColorText.Text = $"{Hex(c)}  ·  {c.R}, {c.G}, {c.B}";
            }

            InfoText.Text = text;
            Info.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double ix = dip.X + 16, iy = dip.Y + 20;
            // Auf dem Monitor des Mauszeigers bleiben, nicht auf den Nachbarn ragen
            var mon = ScreenCapture.MonitorAt((int)px.X + _shot.Left, (int)px.Y + _shot.Top);
            double right = Math.Min(Root.Width, (mon.X + mon.Width - _shot.Left) / _scale);
            double bottom = Math.Min(Root.Height, (mon.Y + mon.Height - _shot.Top) / _scale);
            if (ix + Info.DesiredSize.Width > right) ix = dip.X - Info.DesiredSize.Width - 12;
            if (iy + Info.DesiredSize.Height > bottom) iy = Math.Max(0, dip.Y - Info.DesiredSize.Height - 12);
            Canvas.SetLeft(Info, ix); Canvas.SetTop(Info, iy);
        }

        private Color? _color; // Farbe unter dem Mauszeiger, null beim Aufziehen und außerhalb des Bildes

        internal static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        internal static Color? ColorAt(BitmapSource img, Point px)
        {
            int x = (int)Math.Floor(px.X), y = (int)Math.Floor(px.Y);
            if (x < 0 || y < 0 || x >= img.PixelWidth || y >= img.PixelHeight) return null;
            var p = Img.Pixels(Img.Crop(img, new Int32Rect(x, y, 1, 1)));
            return Color.FromRgb(p[2], p[1], p[0]);
        }

        /// <summary>Bei Anfragen von außen gesperrt: dort könnte das C beim Tippen in einem anderen Programm fallen.</summary>
        internal static bool CopiesColor(Key key, ModifierKeys modifiers, bool requestedByAi) =>
            !requestedByAi && key == Key.C && (modifiers is ModifierKeys.None or ModifierKeys.Control);

        private void CopyColor(Color c)
        {
            Finish(null);
            try
            {
                PrivateClipboard.SetText(Hex(c), false);
                Toast.Show(Lang.T("Farbe kopiert", "Color copied"), Hex(c), ToastKind.Success, 2.5);
            }
            catch (Exception ex) { Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6); }
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Finish(null);
            else if (_adjust is { } area)
            {
                if (_start != null) return; // erst die Maus loslassen
                if (e.Key == Key.Enter) Finish(area);
                else e.Handled = Nudge(e.Key);
            }
            else if (_start == null && _color is { } color && CopiesColor(e.Key, Keyboard.Modifiers, _requestedByAi)) CopyColor(color);
            // Bei Anfragen einer KI gesperrt: dort könnte das L beim Tippen in einem anderen Programm fallen
            else if (e.Key == Key.L && _start == null && !_requestedByAi && LastInImage(_shot) is { } last) TakeOrAdjust(last);
            // Eingabe ohne Auswahl = ganzer Monitor unter dem Mauszeiger
            else if (_start == null && ConfirmsWholeMonitor(e.Key, Keyboard.Modifiers, _requestedByAi))
            {
                var m = ScreenCapture.MonitorUnderCursor();
                Finish(new Int32Rect(m.X - _shot.Left, m.Y - _shot.Top, m.Width, m.Height));
            }
        }

        /// <summary>Bei Anfragen einer KI nur Strg+Eingabe, damit Tippen nicht versehentlich den Bildschirm freigibt.</summary>
        internal static bool ConfirmsWholeMonitor(Key key, ModifierKeys modifiers, bool requestedByAi) =>
            requestedByAi ? key == Key.Enter && modifiers == ModifierKeys.Control : key is Key.Enter or Key.Space;

        /// <summary>Der letzte Bereich in Bildpixeln oder null, wenn er nicht mehr ganz auf dem Bildschirm liegt (z. B. Monitor abgesteckt).</summary>
        internal static Int32Rect? LastInImage(ScreenShot shot)
        {
            if (LastArea is not { } a) return null;
            var r = new Int32Rect(a.X - shot.Left, a.Y - shot.Top, a.Width, a.Height);
            return Img.Clamp(shot.Image, r) == r ? r : null;
        }

        private void Finish(Int32Rect? r)
        {
            if (_done) return;
            _done = true;
            if (r is { } taken) LastArea = new Int32Rect(taken.X + _shot.Left, taken.Y + _shot.Top, taken.Width, taken.Height);
            _tcs.TrySetResult(r);
            Close();
        }
    }
}
