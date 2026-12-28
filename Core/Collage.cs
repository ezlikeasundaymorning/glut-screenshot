using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>Setzt mehrere Screenshots für einen Vergleich zu einem Bild zusammen, jeder mit einer Kopfzeile.</summary>
    public static class Collage
    {
        internal const int MaxImages = 4, Header = 34, Gap = 12, MinCell = 170;
        internal const long MaxPixels = 40_000_000;

        /// <summary>Nebeneinander oder untereinander – je nachdem, wobei die längste Seite kürzer bleibt. KIs verkleinern danach.</summary>
        internal static bool SideBySide(IReadOnlyList<BitmapSource> images)
        {
            int CellW(BitmapSource i) => Math.Max(MinCell, i.PixelWidth);
            int gaps = Gap * (images.Count - 1);
            int row = Math.Max(images.Sum(CellW) + gaps, images.Max(i => i.PixelHeight) + Header);
            int column = Math.Max(images.Max(CellW), images.Sum(i => i.PixelHeight + Header) + gaps);
            return row <= column;
        }

        /// <summary>null = das Ergebnis wäre zu groß.</summary>
        public static BitmapSource Compare(IReadOnlyList<(BitmapSource Image, string Label)> shots)
        {
            var images = shots.Select(s => s.Image).ToList();
            bool side = SideBySide(images);
            var cells = images.Select(i => (W: Math.Max(MinCell, i.PixelWidth), H: i.PixelHeight + Header)).ToList();
            int gaps = Gap * (shots.Count - 1);
            int w = side ? cells.Sum(c => c.W) + gaps : cells.Max(c => c.W);
            int h = side ? cells.Max(c => c.H) : cells.Sum(c => c.H) + gaps;
            if ((long)w * h > MaxPixels) return null;

            // Pixel direkt kopieren: So bleiben die Screenshots unverändert scharf
            var px = new byte[w * h * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = 0x1C; px[i + 1] = 0x1F; px[i + 2] = 0x1E; px[i + 3] = 255; }
            int x = 0, y = 0;
            for (int n = 0; n < shots.Count; n++)
            {
                Put(px, w, RenderHeader(cells[n].W, shots[n].Label), x, y);
                Put(px, w, images[n], x, y + Header);
                if (side) x += cells[n].W + Gap; else y += cells[n].H + Gap;
            }
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            result.Freeze();
            return result;
        }

        private static void Put(byte[] target, int targetWidth, BitmapSource src, int x, int y)
        {
            var from = Img.Pixels(src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0));
            int stride = src.PixelWidth * 4;
            for (int row = 0; row < src.PixelHeight; row++)
                Buffer.BlockCopy(from, row * stride, target, ((y + row) * targetWidth + x) * 4, stride);
        }

        private static BitmapSource RenderHeader(int width, string label)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x33, 0x34, 0x2E)), null, new Rect(0, 0, width, Header));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF2, 0x8C, 0x28)), null, new Rect(0, 0, 4, Header));
                var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Cascadia Code, Cascadia Mono, Consolas"), 18, new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xDA)), 1.0);
                dc.DrawText(text, new Point(14, (Header - text.Height) / 2));
            }
            var rtb = new RenderTargetBitmap(width, Header, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return rtb;
        }
    }
}