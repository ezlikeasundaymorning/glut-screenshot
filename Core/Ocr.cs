using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Glut.Core
{
    public record OcrWord(string Text, Rect Box);
    public record OcrLine(string Text, List<OcrWord> Words);
    public record SensitiveHit(string Kind, string Value, Rect Box);

    /// <summary>Texterkennung mit der eingebauten Windows-OCR – läuft komplett offline.</summary>
    public static class Ocr
    {
        /// <summary>Nur für den Selbsttest: tut so, als wäre keine Texterkennung verfügbar.</summary>
        internal static bool SimulateFailure;

        internal static bool IsAvailable => (OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"))) != null;

        public static async Task<List<OcrLine>> RecognizeAsync(BitmapSource image)
        {
            if (SimulateFailure) throw new InvalidOperationException("Texterkennung nicht verfügbar (Selbsttest).");
            var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                         ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"))
                         ?? throw new InvalidOperationException(
                             Lang.T("Keine Sprache für die Texterkennung installiert. In Windows unter Einstellungen → Zeit und Sprache → Sprache ein Sprachpaket hinzufügen.",
                                 "No language for text recognition is installed. Add a language pack in Windows under Settings → Time & language → Language."));

            if (image.PixelHeight <= StripFrom) return await RecognizeAsync(engine, image);

            // Lange Bilder in Streifen lesen: verkleinert würde die Erkennung Text (und sensible Daten) übersehen.
            // Jede Zeile gehört zu dem Streifen, in dessen Kern ihre Mitte liegt; doppelte an den Grenzen fallen weg.
            var all = new List<OcrLine>();
            int h = image.PixelHeight, step = StripHeight - StripOverlap;
            for (int y = 0; ; y += step)
            {
                bool last = y + StripHeight >= h;
                double from = y == 0 ? 0 : y + StripOverlap / 2 - 6, to = last ? h : y + StripHeight - StripOverlap / 2 + 6;
                foreach (var line in await RecognizeAsync(engine, Img.Crop(image, new Int32Rect(0, y, image.PixelWidth, Math.Min(StripHeight, h - y)))))
                {
                    if (line.Words.Count == 0) continue;
                    var moved = new OcrLine(line.Text, line.Words.Select(w => w with { Box = Rect.Offset(w.Box, 0, y) }).ToList());
                    double mid = Middle(moved);
                    if (mid < from || mid > to) continue;
                    if (all.Any(o => o.Text == moved.Text && Math.Abs(Middle(o) - mid) < 8 && Math.Abs(o.Words[0].Box.X - moved.Words[0].Box.X) < 8)) continue;
                    all.Add(moved);
                }
                if (last) return all;
            }
        }

        private const int StripFrom = 2400, StripHeight = 1500, StripOverlap = 160;

        private static double Middle(OcrLine line) => line.Words.Average(w => w.Box.Y + w.Box.Height / 2);

        private static async Task<List<OcrLine>> RecognizeAsync(OcrEngine engine, BitmapSource image)
        {
            // Kleine Bilder hochskalieren: Windows-OCR erkennt größere Schrift deutlich besser
            double scale = 1;
            uint max = OcrEngine.MaxImageDimension;
            if (image.PixelWidth < 1600 && image.PixelHeight < 1600 && image.PixelWidth * 2 <= max && image.PixelHeight * 2 <= max)
                scale = 2;
            BitmapSource src = scale == 1 ? image : new TransformedBitmap(image, new ScaleTransform(scale, scale));
            if (src.PixelWidth > max || src.PixelHeight > max)
            {
                double s = Math.Min((double)max / src.PixelWidth, (double)max / src.PixelHeight);
                src = new TransformedBitmap(image, new ScaleTransform(s, s));
                scale = s;
            }

            var softwareBitmap = await ToSoftwareBitmap(src);
            var result = await engine.RecognizeAsync(softwareBitmap);

            var lines = new List<OcrLine>();
            foreach (var line in result.Lines)
            {
                var words = line.Words.Select(w => new OcrWord(w.Text,
                    new Rect(w.BoundingRect.X / scale, w.BoundingRect.Y / scale, w.BoundingRect.Width / scale, w.BoundingRect.Height / scale))).ToList();
                lines.Add(new OcrLine(string.Join(" ", words.Select(w => w.Text)), words));
            }
            return lines;
        }

        public static string ToText(List<OcrLine> lines) => string.Join(Environment.NewLine, lines.Select(l => l.Text));

        private static async Task<SoftwareBitmap> ToSoftwareBitmap(BitmapSource src)
        {
            var bytes = Img.Encode(src, "png");
            var ras = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(ras.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
                writer.DetachStream();
            }
            ras.Seek(0);
            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
            return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        }

        // ================= Sensible Daten =================

        private static readonly (string Kind, Regex Rx)[] Patterns =
        {
            ("E-Mail", new Regex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}", RegexOptions.Compiled)),
            ("IBAN", new Regex(@"\b[A-Z]{2}\d{2}(?:\s?[A-Z0-9]{4}){2,7}(?:\s?[A-Z0-9]{1,4})?\b", RegexOptions.Compiled)),
            ("API-Schlüssel", new Regex(@"\b(?:sk-(?:ant-)?[A-Za-z0-9_\-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_\-]{30,}|xox[abprs]-[A-Za-z0-9\-]{10,}|eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]+)", RegexOptions.Compiled)),
            ("Token", new Regex(@"\b(?=[A-Za-z0-9_\-]*\d)(?=[A-Za-z0-9_\-]*[A-Za-z])[A-Za-z0-9_\-]{32,}\b", RegexOptions.Compiled)),
            ("Telefon", new Regex(@"(?:\+|00)\d{1,3}[\s/\-]?(?:\(0\)\s?)?\d{2,5}(?:[\s/\-]?\d{2,}){1,4}|\b0\d{2,5}[\s/\-]\d{3,}(?:[\s\-]?\d{2,})*", RegexOptions.Compiled)),
            ("Kartennummer", new Regex(@"\b(?:\d[ \-]?){13,19}\b", RegexOptions.Compiled)),
        };

        public static List<SensitiveHit> FindSensitive(List<OcrLine> lines)
        {
            var hits = new List<SensitiveHit>();
            foreach (var line in lines)
            {
                // Zeichenpositionen der einzelnen Wörter im Zeilentext merken
                var spans = new List<(int Start, int End, OcrWord Word)>();
                int pos = 0;
                foreach (var w in line.Words)
                {
                    spans.Add((pos, pos + w.Text.Length, w));
                    pos += w.Text.Length + 1;
                }

                var taken = new List<(int, int)>();
                foreach (var (kind, rx) in Patterns)
                {
                    foreach (Match m in rx.Matches(line.Text))
                    {
                        int s = m.Index, e = m.Index + m.Length;
                        if (taken.Any(t => s < t.Item2 && e > t.Item1)) continue; // schon von einem genaueren Muster erfasst
                        if (kind == "Kartennummer" && !Luhn(m.Value)) continue;
                        var box = Rect.Empty;
                        foreach (var sp in spans.Where(sp => sp.Start < e && sp.End > s))
                            box.Union(sp.Word.Box);
                        if (box.IsEmpty) continue;
                        box.Inflate(3, 3);
                        hits.Add(new SensitiveHit(kind, m.Value, box));
                        taken.Add((s, e));
                    }
                }
            }
            return hits;
        }

        private static bool Luhn(string s)
        {
            var digits = s.Where(char.IsDigit).Select(c => c - '0').ToArray();
            if (digits.Length < 13) return false;
            int sum = 0; bool dbl = false;
            for (int i = digits.Length - 1; i >= 0; i--)
            {
                int d = digits[i];
                if (dbl) { d *= 2; if (d > 9) d -= 9; }
                sum += d; dbl = !dbl;
            }
            return sum % 10 == 0;
        }
    }
}
