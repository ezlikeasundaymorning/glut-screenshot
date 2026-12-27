using System;
using System.Linq;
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
    /// Ein angehefteter Screenshot: rahmenloses Fenster, das über allen anderen bleibt.
    /// Ziehen = verschieben, Mausrad = Größe, Strg+Mausrad = Deckkraft, Doppelklick = Editor, Esc = schließen.
    /// </summary>
    public class PinWindow : Window
    {
        private readonly BitmapSource _image;
        private readonly Image _view;
        private readonly Int32Rect? _at; // Stelle auf dem Bildschirm, in physischen Pixeln
        private double _dpi = 1;

        internal double ZoomFactor { get; private set; } = 1;

        public PinWindow(BitmapSource image, Int32Rect? at = null)
        {
            _image = image;
            _at = at;
            Title = Lang.T("Glut – angeheftet", "Glut – pinned");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = (Brush)Application.Current.Resources["Bg"];
            WindowStartupLocation = at == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual;
            Cursor = Cursors.SizeAll;

            _view = new Image { Source = image, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(_view, BitmapScalingMode.HighQuality);
            Content = new Border { BorderBrush = (Brush)Application.Current.Resources["Accent"], BorderThickness = new Thickness(1), Child = _view };
            ToolTip = Lang.T("Ziehen = verschieben · Mausrad = Größe · Strg+Mausrad = Deckkraft\nDoppelklick = Editor · Rechtsklick = Menü · Esc = schließen",
                "Drag = move · mouse wheel = size · Ctrl+mouse wheel = opacity\nDouble-click = editor · right-click = menu · Esc = close");
            ToolTipService.SetInitialShowDelay(this, 1200);
            ContextMenu = BuildMenu();

            // Bilder, die höher oder breiter als der Bildschirm sind, passend verkleinern
            var mon = at is { } a ? ScreenCapture.MonitorAt(a.X + a.Width / 2, a.Y + a.Height / 2) : ScreenCapture.MonitorUnderCursor();
            ZoomFactor = FitFactor(image.PixelWidth, image.PixelHeight, mon.Width, mon.Height);
            ApplySize();

            SourceInitialized += (_, _) =>
            {
                _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                ApplySize();
                Place();
            };
            DpiChanged += (_, e) => { _dpi = e.NewDpi.DpiScaleX; ApplySize(); };
            MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2) { OpenEditor(); return; }
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            MouseWheel += (_, e) =>
            {
                double f = e.Delta > 0 ? 1.1 : 1 / 1.1;
                if (Keyboard.Modifiers == ModifierKeys.Control) Opacity = Math.Clamp(Opacity * f, 0.2, 1);
                else ZoomBy(f);
                e.Handled = true;
            };
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) Copy();
            };
        }

        /// <summary>1 = Originalgröße, kleiner nur, wenn das Bild nicht auf den Monitor passt.</summary>
        internal static double FitFactor(int w, int h, int monitorW, int monitorH) =>
            w <= monitorW && h <= monitorH ? 1 : Math.Min(0.85 * monitorW / w, 0.85 * monitorH / h);

        private void Place()
        {
            if (_at is not { } r) return;
            int border = (int)Math.Round(_dpi);
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, r.X - border, r.Y - border, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void ApplySize()
        {
            _view.Width = _image.PixelWidth * ZoomFactor / _dpi;
            _view.Height = _image.PixelHeight * ZoomFactor / _dpi;
            Width = _view.Width + 2; // plus Rahmen
            Height = _view.Height + 2;
        }

        internal void ZoomBy(double factor)
        {
            double longest = Math.Max(_image.PixelWidth, _image.PixelHeight);
            ZoomFactor = Math.Clamp(ZoomFactor * factor, Math.Min(1, 60 / longest), 5);
            ApplySize();
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            void Add(string text, Action click)
            {
                var item = new MenuItem { Header = text };
                item.Click += (_, _) => click();
                menu.Items.Add(item);
            }
            Add(Lang.T("Im Editor öffnen", "Open in the editor"), OpenEditor);
            Add(Lang.T("Kopieren", "Copy"), Copy);
            Add(Lang.T("Originalgröße", "Original size"), () => { ZoomFactor = 1; Opacity = 1; ApplySize(); });
            Add(Lang.T("Schließen", "Close"), Close);
            Add(Lang.T("Alle angehefteten schließen", "Close all pinned"), CloseAll);
            return menu;
        }

        internal static void CloseAll()
        {
            foreach (var w in Application.Current.Windows.OfType<PinWindow>().ToList()) w.Close();
        }

        private void OpenEditor()
        {
            new EditorWindow(_image).Show();
            Close();
        }

        private void Copy()
        {
            PrivateClipboard.SetImage(_image, false);
            Toast.Show(Lang.T("Kopiert", "Copied"), Lang.T("Screenshot liegt in der Zwischenablage.", "The screenshot is in the clipboard."), ToastKind.Success, 2.5);
        }
    }
}
