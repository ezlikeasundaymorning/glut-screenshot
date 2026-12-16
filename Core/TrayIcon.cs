using System;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Glut.Core
{
    /// <summary>Zeichnet das App-Symbol (Sucher-Ecken in Orange) und stellt das dunkle Tray-Menü bereit.</summary>
    public static class AppIcon
    {
        private static readonly Drawing.Color Bg = Drawing.Color.FromArgb(0x1E, 0x1F, 0x1C);
        private static readonly Drawing.Color Accent = Drawing.Color.FromArgb(0xF2, 0x8C, 0x28);

        public static Drawing.Bitmap Draw(int size)
        {
            var bmp = new Drawing.Bitmap(size, size);
            using var g = Drawing.Graphics.FromImage(bmp);
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);
            float s = size / 32f;
            using (var bg = new Drawing.SolidBrush(Bg)) g.FillRectangle(bg, 1 * s, 1 * s, 30 * s, 30 * s);
            using var pen = new Drawing.Pen(Accent, 3 * s) { StartCap = Drawing.Drawing2D.LineCap.Square, EndCap = Drawing.Drawing2D.LineCap.Square };
            float a = 6 * s, b = 26 * s, l = 7 * s;
            // vier Sucher-Ecken
            g.DrawLines(pen, new[] { new Drawing.PointF(a, a + l), new Drawing.PointF(a, a), new Drawing.PointF(a + l, a) });
            g.DrawLines(pen, new[] { new Drawing.PointF(b - l, a), new Drawing.PointF(b, a), new Drawing.PointF(b, a + l) });
            g.DrawLines(pen, new[] { new Drawing.PointF(a, b - l), new Drawing.PointF(a, b), new Drawing.PointF(a + l, b) });
            g.DrawLines(pen, new[] { new Drawing.PointF(b - l, b), new Drawing.PointF(b, b), new Drawing.PointF(b, b - l) });
            using (var dot = new Drawing.SolidBrush(Accent)) g.FillEllipse(dot, 13 * s, 13 * s, 6 * s, 6 * s);
            return bmp;
        }

        public static Drawing.Icon TrayIcon()
        {
            using var bmp = Draw(32);
            return Drawing.Icon.FromHandle(bmp.GetHicon());
        }

        private static BitmapSource _windowIcon;
        public static BitmapSource WindowIcon
        {
            get
            {
                if (_windowIcon == null)
                {
                    using var bmp = Draw(64);
                    _windowIcon = ScreenCapture.ToBitmapSource(bmp);
                }
                return _windowIcon;
            }
        }
    }

    /// <summary>Farben für das WinForms-Tray-Menü passend zum Schema „Glut“.</summary>
    internal class GlutMenuColors : WinForms.ProfessionalColorTable
    {
        private static readonly Drawing.Color Bar = Drawing.Color.FromArgb(0x33, 0x34, 0x2E);
        private static readonly Drawing.Color Surface = Drawing.Color.FromArgb(0x27, 0x28, 0x22);
        private static readonly Drawing.Color Line = Drawing.Color.FromArgb(0x44, 0x45, 0x3E);

        public override Drawing.Color ToolStripDropDownBackground => Bar;
        public override Drawing.Color ImageMarginGradientBegin => Bar;
        public override Drawing.Color ImageMarginGradientMiddle => Bar;
        public override Drawing.Color ImageMarginGradientEnd => Bar;
        public override Drawing.Color MenuBorder => Line;
        public override Drawing.Color MenuItemBorder => Drawing.Color.FromArgb(0xF2, 0x8C, 0x28);
        public override Drawing.Color MenuItemSelected => Surface;
        public override Drawing.Color MenuItemSelectedGradientBegin => Surface;
        public override Drawing.Color MenuItemSelectedGradientEnd => Surface;
        public override Drawing.Color SeparatorDark => Line;
        public override Drawing.Color SeparatorLight => Bar;
    }

    internal class GlutMenuRenderer : WinForms.ToolStripProfessionalRenderer
    {
        private static readonly Drawing.Color Text = Drawing.Color.FromArgb(0xE0, 0xE0, 0xDA);
        private static readonly Drawing.Color Muted = Drawing.Color.FromArgb(0x8F, 0x90, 0x8A);

        public GlutMenuRenderer() : base(new GlutMenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(WinForms.ToolStripItemTextRenderEventArgs e)
        {
            bool shortcut = e.Item is WinForms.ToolStripMenuItem mi && e.Text == mi.ShortcutKeyDisplayString;
            e.TextColor = !e.Item.Enabled ? Muted : shortcut ? Muted : Text;
            base.OnRenderItemText(e);
        }
    }
}
