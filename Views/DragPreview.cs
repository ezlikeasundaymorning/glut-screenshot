using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>Kleines Bild, das beim Herausziehen neben der Maus mitläuft. Klicks und Loslassen gehen hindurch.</summary>
    internal sealed class DragPreview : Window
    {
        private const int Offset = 18; // Pixel neben der Maus, damit das Ziel darunter frei bleibt

        public DragPreview(BitmapSource image, int count)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Glut";
            Opacity = 0.85;

            var picture = new Image { Source = image, MaxWidth = 180, MaxHeight = 120, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var panel = new Grid();
            panel.Children.Add(picture);
            if (count > 1)
                panel.Children.Add(new Border
                {
                    Background = (Brush)Application.Current.Resources["Accent"],
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Padding = new Thickness(6, 1, 6, 1),
                    Child = new TextBlock { Text = count.ToString(), Foreground = Brushes.Black, FontWeight = FontWeights.SemiBold }
                });
            Content = new Border
            {
                BorderBrush = (Brush)Application.Current.Resources["Accent"],
                BorderThickness = new Thickness(2),
                Background = (Brush)Application.Current.Resources["Bg"],
                Child = panel
            };
            SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
                Follow();
            };
        }

        public void Follow()
        {
            if (!Native.GetCursorPos(out var p)) return;
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HWND_TOPMOST, p.X + Offset, p.Y + Offset, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
    }
}
