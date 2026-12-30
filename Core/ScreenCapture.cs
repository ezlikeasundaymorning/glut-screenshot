using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace Glut.Core
{
    /// <summary>Ein eingefrorenes Bild des gesamten virtuellen Bildschirms (alle Monitore).</summary>
    public class ScreenShot
    {
        public BitmapSource Image { get; init; }
        /// <summary>Linke obere Ecke des virtuellen Bildschirms in physischen Pixeln (kann negativ sein).</summary>
        public int Left { get; init; }
        public int Top { get; init; }
        /// <summary>Fenster zum Zeitpunkt der Aufnahme, vorderstes zuerst, in Bildpixeln.</summary>
        public System.Collections.Generic.IReadOnlyList<Int32Rect> Windows { get; init; } = Array.Empty<Int32Rect>();
    }

    public static class ScreenCapture
    {
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        /// <summary>Nimmt alle Monitore in physischen Pixeln auf.</summary>
        public static ScreenShot CaptureVirtualScreen()
        {
            int x = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN);
            int y = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int w = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN);
            int h = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            return new ScreenShot { Image = CaptureRect(x, y, w, h), Left = x, Top = y, Windows = WindowCapture.VisibleWindows(x, y, w, h) };
        }

        public static BitmapSource CaptureRect(int x, int y, int w, int h)
        {
            using var bmp = new Drawing.Bitmap(w, h, Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Drawing.Graphics.FromImage(bmp))
                g.CopyFromScreen(x, y, 0, 0, new Drawing.Size(w, h), Drawing.CopyPixelOperation.SourceCopy);
            return ToBitmapSource(bmp);
        }

        /// <summary>Monitor unter dem Mauszeiger, in physischen Pixeln.</summary>
        public static Int32Rect MonitorUnderCursor()
        {
            Native.GetCursorPos(out var p);
            return MonitorAt(p.X, p.Y);
        }

        /// <summary>Monitor an einer Bildschirmposition, in physischen Pixeln.</summary>
        public static Int32Rect MonitorAt(int x, int y)
        {
            var p = new Native.POINT { X = x, Y = y };
            var mon = Native.MonitorFromPoint(p, 2 /* MONITOR_DEFAULTTONEAREST */);
            var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
            Native.GetMonitorInfo(mon, ref mi);
            var r = mi.rcMonitor;
            return new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        /// <summary>Sichtbarer Rahmen eines Fensters ohne unsichtbaren Schattenrand.</summary>
        public static Int32Rect? WindowBounds(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out var r, Marshal.SizeOf<Native.RECT>()) != 0)
                Native.GetWindowRect(hwnd, out r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w <= 0 || h <= 0) return null;
            return new Int32Rect(r.Left, r.Top, w, h);
        }

        public static BitmapSource ToBitmapSource(Drawing.Bitmap bmp)
        {
            var hBitmap = bmp.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                // In ein festes 96-DPI-Format umwandeln: 1 Bildpixel = 1 Einheit im Editor
                var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                var fixedDpi = BitmapSource.Create(conv.PixelWidth, conv.PixelHeight, 96, 96, PixelFormats.Bgra32, null,
                    CopyPixels(conv), conv.PixelWidth * 4);
                fixedDpi.Freeze();
                return fixedDpi;
            }
            finally { DeleteObject(hBitmap); }
        }

        private static byte[] CopyPixels(BitmapSource src)
        {
            var buf = new byte[src.PixelWidth * src.PixelHeight * 4];
            src.CopyPixels(buf, src.PixelWidth * 4, 0);
            return buf;
        }
    }

    /// <summary>Bildhelfer: Zuschneiden, Verpixeln, Kodieren.</summary>
    public static class Img
    {
        public static BitmapSource Crop(BitmapSource src, Int32Rect r)
        {
            r = Clamp(src, r);
            if (r.Width <= 0 || r.Height <= 0) return src;
            var c = new CroppedBitmap(src, r);
            var copy = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgra32, null, Pixels(c), r.Width * 4);
            copy.Freeze();
            return copy;
        }

        public static Int32Rect Clamp(BitmapSource src, Int32Rect r)
        {
            int x = Math.Max(0, r.X), y = Math.Max(0, r.Y);
            int right = Math.Min(src.PixelWidth, r.X + r.Width), bottom = Math.Min(src.PixelHeight, r.Y + r.Height);
            return new Int32Rect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
        }

        /// <summary>Verpixelt einen Ausschnitt mit Blöcken der Größe <paramref name="block"/>.</summary>
        public static BitmapSource Pixelate(BitmapSource src, Int32Rect r, int block = 12)
        {
            r = Clamp(src, r);
            if (r.Width <= 0 || r.Height <= 0) return null;
            var px = Pixels(new CroppedBitmap(new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0), r));
            int w = r.Width, h = r.Height, stride = w * 4;
            for (int by = 0; by < h; by += block)
            for (int bx = 0; bx < w; bx += block)
            {
                int bw = Math.Min(block, w - bx), bh = Math.Min(block, h - by);
                long sb = 0, sg = 0, sr = 0; int n = bw * bh;
                for (int yy = 0; yy < bh; yy++)
                for (int xx = 0; xx < bw; xx++)
                {
                    int i = (by + yy) * stride + (bx + xx) * 4;
                    sb += px[i]; sg += px[i + 1]; sr += px[i + 2];
                }
                byte b = (byte)(sb / n), g = (byte)(sg / n), rr = (byte)(sr / n);
                for (int yy = 0; yy < bh; yy++)
                for (int xx = 0; xx < bw; xx++)
                {
                    int i = (by + yy) * stride + (bx + xx) * 4;
                    px[i] = b; px[i + 1] = g; px[i + 2] = rr; px[i + 3] = 255;
                }
            }
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }

        /// <summary>Füllt Rechtecke schwarz (Schwärzen ohne Editor).</summary>
        public static BitmapSource FillBlack(BitmapSource src, System.Collections.Generic.IEnumerable<Rect> rects)
        {
            var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
            var px = Pixels(conv);
            foreach (var r in rects)
            {
                int x0 = Math.Max(0, (int)r.X), y0 = Math.Max(0, (int)r.Y);
                int x1 = Math.Min(w, (int)Math.Ceiling(r.Right)), y1 = Math.Min(h, (int)Math.Ceiling(r.Bottom));
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = y * stride + x * 4;
                    px[i] = 0; px[i + 1] = 0; px[i + 2] = 0; px[i + 3] = 255;
                }
            }
            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            result.Freeze();
            return result;
        }

        /// <summary>Verkleinert so, dass die längere Seite höchstens <paramref name="maxEdge"/> Pixel hat.</summary>
        public static BitmapSource FitWithin(BitmapSource src, int maxEdge)
        {
            int longest = Math.Max(src.PixelWidth, src.PixelHeight);
            if (longest <= maxEdge) return src;
            double s = (double)maxEdge / longest;
            // Sehr schmale Bilder nicht auf null Pixel Breite oder Höhe verkleinern
            var t = new TransformedBitmap(src, new ScaleTransform(Math.Max(s, 1.0 / src.PixelWidth), Math.Max(s, 1.0 / src.PixelHeight)));
            var conv = new FormatConvertedBitmap(t, PixelFormats.Bgra32, null, 0);
            var result = BitmapSource.Create(conv.PixelWidth, conv.PixelHeight, 96, 96, PixelFormats.Bgra32, null, Pixels(conv), conv.PixelWidth * 4);
            result.Freeze();
            return result;
        }

        /// <summary>
        /// Teilt sehr lange Bilder (Scrollaufnahmen) in höchstens acht Abschnitte mit etwas Überlappung.
        /// KIs verkleinern Bilder stark, ein langer Streifen wäre danach nicht mehr lesbar.
        /// </summary>
        public static System.Collections.Generic.List<BitmapSource> SplitTall(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight;
            if (h <= 1800 || h <= 2.2 * w) return new() { src };
            const int overlap = 40, maxParts = 8;
            int slice = Math.Max(1000, (int)(w * 1.4));
            int parts = Math.Min(maxParts, (int)Math.Ceiling((double)(h - overlap) / (slice - overlap)));
            slice = (int)Math.Ceiling((double)(h - overlap) / parts) + overlap;
            var result = new System.Collections.Generic.List<BitmapSource>();
            for (int i = 0; i < parts; i++)
            {
                int y = i * (slice - overlap);
                result.Add(Crop(src, new Int32Rect(0, y, w, Math.Min(slice, h - y))));
            }
            return result;
        }

        /// <summary>
        /// Nimmt die Zeilen (oder Spalten) von <paramref name="from"/> bis vor <paramref name="to"/> heraus und schiebt den Rest zusammen.
        /// null = es bliebe fast nichts übrig.
        /// </summary>
        /// <param name="seam">Gestrichelte Linie an der Schnittstelle, damit man sieht, dass etwas fehlt.</param>
        public static BitmapSource CutOut(BitmapSource src, bool rows, int from, int to, bool seam)
        {
            var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, size = rows ? h : w;
            from = Math.Max(0, from);
            to = Math.Min(size, to);
            int left = size - (to - from);
            if (to <= from || left < 8) return null;
            var px = Pixels(conv);
            int nw = rows ? w : left, nh = rows ? left : h, stride = w * 4, newStride = nw * 4;
            var joined = new byte[newStride * nh];
            for (int y = 0; y < nh; y++)
            {
                if (rows) Buffer.BlockCopy(px, (y < from ? y : y + to - from) * stride, joined, y * newStride, stride);
                else
                {
                    Buffer.BlockCopy(px, y * stride, joined, y * newStride, from * 4);
                    Buffer.BlockCopy(px, y * stride + to * 4, joined, y * newStride + from * 4, (w - to) * 4);
                }
            }
            if (seam && from > 0 && to < size) // ein Streifen am Rand ist nur zugeschnitten
                for (int k = 0; k < (rows ? nw : nh); k++)
                {
                    if (k % 10 >= 6) continue;
                    for (int across = from - 1; across <= from; across++)
                    {
                        int i = rows ? across * newStride + k * 4 : k * newStride + across * 4;
                        joined[i] = joined[i + 1] = joined[i + 2] = 0x80;
                        joined[i + 3] = 255;
                    }
                }
            var result = BitmapSource.Create(nw, nh, 96, 96, PixelFormats.Bgra32, null, joined, newStride);
            result.Freeze();
            return result;
        }

        public static byte[] Pixels(BitmapSource src)
        {
            var buf = new byte[src.PixelWidth * src.PixelHeight * 4];
            src.CopyPixels(buf, src.PixelWidth * 4, 0);
            return buf;
        }

        public static byte[] Encode(BitmapSource src, string format, int jpegQuality = 90)
        {
            if (format == "webp") return ImageFiles.ToWebp(src);
            if (format == "pdf") return ImageFiles.ToPdf(src);
            BitmapEncoder enc = format == "jpg"
                ? new JpegBitmapEncoder { QualityLevel = jpegQuality }
                : new PngBitmapEncoder();
            // JPG kennt keine Transparenz → vorher auf Weiß/Bgr32
            var frameSrc = format == "jpg" ? new FormatConvertedBitmap(src, PixelFormats.Bgr32, null, 0) : src;
            enc.Frames.Add(BitmapFrame.Create(frameSrc));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }

        /// <summary>Wandelt in ein GDI-Bitmap (für die Zwischenablage im Bitmap-Format).</summary>
        public static Drawing.Bitmap ToGdi(BitmapSource src)
        {
            using var ms = new MemoryStream(Encode(src, "png"));
            using var tmp = new Drawing.Bitmap(ms);
            return new Drawing.Bitmap(tmp);
        }
    }
}
