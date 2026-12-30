using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode.Internal;

namespace Glut.Core
{
    /// <summary>Inhalt eines QR-Codes und seine Stelle im Bild.</summary>
    public record QrCode(string Text, Rect Box);

    /// <summary>Liest QR-Codes auf dem eigenen Rechner. Der Inhalt wird nur gezeigt und kopiert, nie geöffnet.</summary>
    public static class QrReader
    {
        public static async Task<List<QrCode>> ReadAsync(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            if (Math.Min(w, h) < 21) return new(); // der kleinste QR-Code hat 21 × 21 Felder
            var px = Img.Pixels(image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0));
            return await Task.Run(() => Read(px, w, h));
        }

        private static List<QrCode> Read(byte[] px, int w, int h)
        {
            var source = new RGBLuminanceSource(px, w, h, RGBLuminanceSource.BitmapFormat.BGRA32);
            var found = Decode(source);
            // Helle Codes auf dunklem Grund (Dark Mode)
            foreach (var code in Decode(source.invert()))
                if (!found.Any(f => f.Text == code.Text && f.Box.IntersectsWith(code.Box))) found.Add(code);
            return found.OrderBy(c => c.Box.Top).ThenBy(c => c.Box.Left).ToList();
        }

        private static List<QrCode> Decode(LuminanceSource source)
        {
            var reader = new BarcodeReaderGeneric();
            reader.Options.PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE };
            reader.Options.TryHarder = true;
            var results = reader.DecodeMultiple(source);
            if (results == null || results.Length == 0)
                results = reader.Decode(source) is { } single ? new[] { single } : Array.Empty<Result>();
            return results.Where(r => !string.IsNullOrEmpty(r.Text)).Select(r => new QrCode(r.Text, BoxOf(r.ResultPoints))).ToList();
        }

        /// <summary>Die Punkte liegen in der Mitte der drei Eckmarken, bis zum Rand sind es noch 3,5 Felder.</summary>
        private static Rect BoxOf(ResultPoint[] points)
        {
            var known = (points ?? Array.Empty<ResultPoint>()).Where(p => p != null).ToList();
            if (known.Count == 0) return Rect.Empty;
            var box = new Rect(new Point(known.Min(p => p.X), known.Min(p => p.Y)), new Point(known.Max(p => p.X), known.Max(p => p.Y)));
            var marks = known.OfType<FinderPattern>().ToList();
            double margin = marks.Count > 0 ? marks.Max(m => m.EstimatedModuleSize) * 4.5 : Math.Max(box.Width, box.Height) * 0.15;
            box.Inflate(margin, margin);
            return box;
        }

        /// <summary>Entfernt „Wörter“, die die Texterkennung im Muster der Codes zu sehen glaubt.</summary>
        internal static List<OcrLine> WithoutCodes(List<OcrLine> lines, List<QrCode> codes)
        {
            if (codes.Count == 0) return lines;
            bool Inside(OcrWord w) => codes.Any(c => c.Box.Contains(new Point(w.Box.X + w.Box.Width / 2, w.Box.Y + w.Box.Height / 2)));
            return lines.Select(l => l.Words.Any(Inside) ? Keep(l.Words.Where(w => !Inside(w)).ToList()) : l).Where(l => l.Words.Count > 0).ToList();
            static OcrLine Keep(List<OcrWord> words) => new(string.Join(" ", words.Select(w => w.Text)), words);
        }
    }
}
