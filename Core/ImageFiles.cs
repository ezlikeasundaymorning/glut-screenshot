using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Glut.Core
{
    /// <summary>Dateiformate, die Windows nicht selbst schreiben kann: WebP und PDF.</summary>
    public static class ImageFiles
    {
        /// <summary>Reihenfolge wie im Dialog „Speichern unter“.</summary>
        public static readonly string[] Formats = { "png", "jpg", "webp", "pdf" };

        /// <summary>Größte Seite, die das WebP-Format erlaubt.</summary>
        internal const int WebpMaxEdge = 16383;

        public static string Clean(string format) => Formats.Contains(format) ? format : "png";

        /// <summary>Format nach der Dateiendung; unbekannte Endungen werden PNG.</summary>
        public static string FromPath(string path)
        {
            var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            return ext == "jpeg" ? "jpg" : Clean(ext);
        }

        private static byte[] Bgra(BitmapSource src) =>
            Img.Pixels(src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0));

        /// <summary>Verlustfrei, damit Schrift scharf bleibt.</summary>
        internal static byte[] ToWebp(BitmapSource src)
        {
            if (Math.Max(src.PixelWidth, src.PixelHeight) > WebpMaxEdge)
                throw new InvalidOperationException(Lang.T($"Für WebP ist das Bild zu groß (höchstens {WebpMaxEdge} Pixel pro Seite). Speichere es als PNG.", $"The image is too large for WebP (at most {WebpMaxEdge} pixels per side). Save it as PNG."));
            var pin = GCHandle.Alloc(Bgra(src), GCHandleType.Pinned);
            try
            {
                using var map = new SKPixmap(new SKImageInfo(src.PixelWidth, src.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Unpremul), pin.AddrOfPinnedObject());
                using var data = map.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 75))
                                 ?? throw new InvalidOperationException(Lang.T("Das Bild konnte nicht als WebP gespeichert werden.", "The image could not be saved as WebP."));
                return data.ToArray();
            }
            finally { pin.Free(); }
        }

        /// <summary>Eine PDF-Seite in der Größe des Bildes (96 dpi), verlustfrei und ohne Metadaten.</summary>
        internal static byte[] ToPdf(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight;
            var px = Bgra(src);
            using var packed = new MemoryStream();
            using (var zip = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                byte[] row = new byte[w * 3], above = new byte[w * 3], line = new byte[w * 3 + 1];
                line[0] = 2; // PNG-Filter „Up“: nur der Unterschied zur Zeile darüber, das packt Screenshots viel kleiner
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0, i = y * w * 4, o = 0; x < w; x++, i += 4, o += 3)
                    {
                        int a = px[i + 3], white = 255 * (255 - a); // PDF hier ohne Transparenz → auf Weiß
                        row[o] = (byte)((px[i + 2] * a + white + 127) / 255);
                        row[o + 1] = (byte)((px[i + 1] * a + white + 127) / 255);
                        row[o + 2] = (byte)((px[i] * a + white + 127) / 255);
                    }
                    for (int i = 0; i < row.Length; i++) line[i + 1] = (byte)(row[i] - above[i]);
                    zip.Write(line);
                    (row, above) = (above, row);
                }
            }

            double scale = Math.Min(0.75, 14400.0 / Math.Max(w, h)); // Seiten über 14.400 Punkt öffnen viele Programme nicht
            string pw = (w * scale).ToString("0.###", CultureInfo.InvariantCulture), ph = (h * scale).ToString("0.###", CultureInfo.InvariantCulture);
            var content = $"q {pw} 0 0 {ph} 0 0 cm /Im0 Do Q";

            using var pdf = new MemoryStream();
            var starts = new long[6];
            void Text(string s) => pdf.Write(Encoding.ASCII.GetBytes(s));
            void Obj(int n, string s) { starts[n] = pdf.Position; Text($"{n} 0 obj\n{s}"); }
            Text("%PDF-1.4\n");
            pdf.Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' }); // kennzeichnet die Datei als binär
            Obj(1, "<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            Obj(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            Obj(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {pw} {ph}] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>\nendobj\n");
            Obj(4, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");
            Obj(5, $"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {w} >> /Length {packed.Length} >>\nstream\n");
            packed.WriteTo(pdf);
            Text("\nendstream\nendobj\n");
            long xref = pdf.Position;
            Text("xref\n0 6\n0000000000 65535 f \n");
            for (int n = 1; n < 6; n++) Text($"{starts[n]:D10} 00000 n \n");
            Text($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            return pdf.ToArray();
        }
    }
}
