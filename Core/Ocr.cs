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

        private const int MaxMissedCells = 400;

        /// <summary>Wie <see cref="RecognizeAsync(BitmapSource)"/>, liest aber in Tabellen mit Gitterlinien übersehene Felder einzeln nach.</summary>
        public static async Task<List<OcrLine>> RecognizeTableAsync(BitmapSource image)
        {
            var lines = await RecognizeAsync(image);
            var words = lines.SelectMany(l => l.Words).ToList();
            var missed = TableGrid.Find(image, words)?.MissedCells(image, words);
            if (missed == null || missed.Count == 0) return lines;
            var engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));
            foreach (var cell in missed.Take(MaxMissedCells)) // bei sehr langen Tabellen dauerte es sonst zu lange
            {
                foreach (var found in await RecognizeCell(engine, Img.Crop(image, cell)))
                {
                    var moved = new OcrLine(found.Text, found.Words.Select(w => w with { Box = Rect.Offset(w.Box, cell.X, cell.Y) }).ToList());
                    // Hinter die Zeile, die im Bild am nächsten steht, damit auch der normale Text lesbar bleibt
                    int near = lines.Count == 0 ? -1 : Enumerable.Range(0, lines.Count).Where(i => lines[i].Words.Count > 0)
                        .MinBy(i => lines[i].Words.Min(w => Math.Abs(w.Box.Top - moved.Words[0].Box.Top) * 4 + Math.Abs(w.Box.Right - moved.Words[0].Box.Left)));
                    lines.Insert(near + 1, moved);
                }
            }
            return lines;
        }

        /// <summary>
        /// Sehr kurzen Text wie „CA“ oder „7,2“ überliest Windows je nach Größe. Deshalb mehrere Versuche: doppelt und vierfach
        /// vergrößert, danach dreimal nebeneinander. Dann zählt das Ergebnis nur, wenn alle drei gleich gelesen wurden.
        /// </summary>
        private static async Task<List<OcrLine>> RecognizeCell(OcrEngine engine, BitmapSource cell)
        {
            foreach (var (zoom, repeat) in new[] { (2, 1), (4, 1), (2, 3), (3, 3) })
            {
                if (repeat > 1 && cell.PixelWidth > 200) break; // Wiederholen hilft nur bei kurzem Text in schmalen Feldern
                const double margin = 40;
                double step = (cell.PixelWidth + 10) * zoom;
                double w = step * repeat + 2 * margin, h = cell.PixelHeight * zoom + 2 * margin;
                var edge = Img.Pixels(Img.Crop(cell, new Int32Rect(0, 0, 1, 1)));
                var drawing = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
                using (var dc = drawing.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(edge[2], edge[1], edge[0])), null, new Rect(0, 0, w, h));
                    for (int i = 0; i < repeat; i++) dc.DrawImage(cell, new Rect(margin + i * step, margin, cell.PixelWidth * zoom, cell.PixelHeight * zoom));
                }
                var big = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
                big.Render(drawing);
                var words = (await engine.RecognizeAsync(await ToSoftwareBitmap(big))).Lines.SelectMany(l => l.Words).Select(x => new OcrWord(x.Text,
                    new Rect((x.BoundingRect.X - margin) / zoom, (x.BoundingRect.Y - margin) / zoom, x.BoundingRect.Width / zoom, x.BoundingRect.Height / zoom))).ToList();
                if (repeat > 1)
                {
                    if (words.Count != repeat || words.Any(x => x.Text != words[0].Text)) continue;
                    words = words.OrderBy(x => x.Box.Left).Take(1).ToList();
                }
                if (words.Count == 0) continue;
                // Am Rand des Felds liegende Kästchen hineinrücken, sonst landet das Wort im Nachbarfeld
                var inside = new Rect(0, 0, cell.PixelWidth, cell.PixelHeight);
                words = words.Select(x => x with { Box = Rect.Intersect(x.Box, inside) }).Where(x => !x.Box.IsEmpty).ToList();
                if (words.Count > 0) return new List<OcrLine> { new(string.Join(" ", words.Select(x => x.Text)), words) };
            }
            return new List<OcrLine>();
        }

        private const int StripFrom = 2400, StripHeight = 1500, StripOverlap = 160;

        private static double Middle(OcrLine line) => line.Words.Average(w => w.Box.Y + w.Box.Height / 2);

        private static async Task<List<OcrLine>> RecognizeAsync(OcrEngine engine, BitmapSource image)
        {
            // Kleine Bilder hochskalieren: Windows-OCR erkennt größere Schrift deutlich besser
            double scale = 1;
            uint max = OcrEngine.MaxImageDimension;
            if (image.PixelWidth <= 2600 && image.PixelHeight < 1600 && image.PixelWidth * 2 <= max && image.PixelHeight * 2 <= max)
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
            ("API-Schlüssel", new Regex(@"\b(?:sk-(?:ant-)?[A-Za-z0-9_\-]{16,}|gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|glpat-[A-Za-z0-9_\-]{16,}|[sr]k_(?:live|test)_[A-Za-z0-9]{16,}|whsec_[A-Za-z0-9]{16,}|npm_[A-Za-z0-9]{30,}|hf_[A-Za-z0-9]{20,}|SG\.[A-Za-z0-9_\-]{16,}\.[A-Za-z0-9_\-]{16,}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_\-]{30,}|xox[abprs]-[A-Za-z0-9\-]{10,}|eyJ[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]{10,}\.[A-Za-z0-9_\-]+)", RegexOptions.Compiled)),
            ("Token", new Regex(@"\b(?=[A-Za-z0-9_\-]*\d)(?=[A-Za-z0-9_\-]*[A-Za-z])[A-Za-z0-9_\-]{32,}\b", RegexOptions.Compiled)),
            ("Telefon", new Regex(@"(?:\+|00)\d{1,3}[\s/\-]?(?:\(0\)\s?)?\d{2,5}(?:[\s/\-]?\d{2,}){1,4}|\b0\d{2,5}[\s/\-]\d{3,}(?:[\s\-]?\d{2,})*", RegexOptions.Compiled)),
            ("Kartennummer", new Regex(@"\b(?:\d[ \-]?){13,19}\b", RegexOptions.Compiled)),
        };

        public const string Credentials = "Zugangsdaten", PrivateKey = "Privater Schlüssel", CustomTerm = "Eigener Begriff";

        /// <summary>Alle Fundarten, auch die ohne festes Muster.</summary>
        internal static IEnumerable<string> AllKinds => Patterns.Select(p => p.Kind).Concat(new[] { Credentials, PrivateKey, CustomTerm });

        private const string SecretLabel = @"[\w\-]*(?:passwor[dt]|kennwort|passwd|passphrase|(?<![\p{L}])pwd|(?:client|app)[ _\-]?secret|secret[ _\-]?key|access[ _\-]?key|accountkey|api[ _\-]?key|api[ _\-]?schlüssel|(?:access|auth|bearer|refresh)[ _\-]?token)(?:\s?\([^)]{1,30}\))?[""']?\s?[:=]";

        /// <summary>Wert hinter „Passwort:“ und Ähnlichem. Er reicht bis zur nächsten Beschriftung oder zum Zeilenende, denn die Texterkennung trennt Passwörter gern.</summary>
        private static readonly Regex Labelled = new(SecretLabel + @"\s*[""']?(?<v>\S.*?)(?=\s+[\w\-]+\s?[:=](?:\s|$)|$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex LabelOnly = new(SecretLabel + @"\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PinCode = new(@"(?<![\p{L}\p{N}])(?:pin|puk|tan)(?:-?code|-?nummer)?\s?[:=]\s*(?<v>\d[\d ]{2,9}\d)(?!\d)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex UrlLogin = new(@"://[^\s:/@]+:(?<v>[^\s@/]+)@", RegexOptions.Compiled);
        /// <summary>Kein Geheimnis: Platzhalter und Typnamen aus Programmcode, die nächste Beschriftung.</summary>
        private static readonly Regex NoSecret = new(@"^(?:string|str|null|none|nil|true|false|undefined|required|optional)\b|^[\w\-]+\s?[:=]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static bool IsSecret(string value) => value.Count(char.IsLetterOrDigit) >= 3 && !NoSecret.IsMatch(value);

        /// <summary>Eigener Begriff als Muster: Groß-/Kleinschreibung und Leerzeichen sind egal, kurze Begriffe zählen nur als ganzes Wort.</summary>
        private static Regex TermPattern(string term)
        {
            var body = string.Join(@"\s*", term.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));
            if (term.Count(char.IsLetterOrDigit) <= 4) body = @"(?<![\p{L}\p{N}])" + body + @"(?![\p{L}\p{N}])";
            return new Regex(body, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        /// <summary>Sucht sensible Stellen. Ohne <paramref name="terms"/> gelten die eigenen Begriffe aus den Einstellungen.</summary>
        public static List<SensitiveHit> FindSensitive(List<OcrLine> lines, IEnumerable<string> terms = null)
        {
            terms ??= App.Instance?.Settings?.SensitiveTerms;
            var own = (terms ?? Array.Empty<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(TermPattern).ToList();
            var hits = new List<SensitiveHit>();
            bool inKey = false; // zwischen „BEGIN … PRIVATE KEY“ und „END“
            foreach (var line in lines)
            {
                if (line.Words.Count == 0) continue;
                bool begin = Regex.IsMatch(line.Text, @"BEGIN\b.*PRIVATE\s*KEY", RegexOptions.IgnoreCase);
                if (begin || inKey)
                {
                    bool end = Regex.IsMatch(line.Text, @"END\b.*PRIVATE\s*KEY", RegexOptions.IgnoreCase);
                    if (begin || end || Regex.IsMatch(line.Text.Replace(" ", ""), @"^[A-Za-z0-9+/=]+$") && (line.Words.Count == 1 || line.Text.Length >= 20))
                    {
                        hits.Add(new SensitiveHit(PrivateKey, line.Text, BoxOf(line.Words)));
                        inKey = !end;
                        continue;
                    }
                    inKey = false;
                }

                // Zeichenpositionen der einzelnen Wörter im Zeilentext merken
                var spans = new List<(int Start, int End, OcrWord Word)>();
                int pos = 0;
                foreach (var w in line.Words)
                {
                    spans.Add((pos, pos + w.Text.Length, w));
                    pos += w.Text.Length + 1;
                }

                var taken = new List<(int Start, int End)>();
                void Add(string kind, int s, int e)
                {
                    var words = spans.Where(sp => sp.Start < e && sp.End > s).Select(sp => sp.Word).ToList();
                    if (words.Count == 0) return;
                    hits.Add(new SensitiveHit(kind, line.Text[s..e], BoxOf(words)));
                    taken.Add((s, e));
                }
                // Nur überspringen, was schon ganz abgedeckt ist: sonst bliebe der Rest eines Passworts sichtbar
                bool Covered(int s, int e) => taken.Any(t => t.Start <= s && t.End >= e);

                foreach (var (kind, rx) in Patterns)
                {
                    foreach (Match m in rx.Matches(line.Text))
                    {
                        int s = m.Index, e = m.Index + m.Length;
                        if (taken.Any(t => s < t.End && e > t.Start)) continue; // schon von einem genaueren Muster erfasst
                        if (kind == "Kartennummer" && !Luhn(m.Value)) continue;
                        Add(kind, s, e);
                    }
                }

                foreach (var rx in new[] { Labelled, PinCode, UrlLogin })
                    foreach (Match m in rx.Matches(line.Text))
                    {
                        var v = m.Groups["v"];
                        if (IsSecret(v.Value) && !Covered(v.Index, v.Index + v.Length)) Add(Credentials, v.Index, v.Index + v.Length);
                    }

                // Formular oder Tabelle: die Beschriftung endet mit „:“, der Wert steht als eigene Zeile rechts daneben
                if (LabelOnly.IsMatch(line.Text) && RightOf(line, lines) is { } value && IsSecret(value.Text))
                {
                    var box = BoxOf(value.Words);
                    if (!hits.Any(h => h.Box.Contains(box))) hits.Add(new SensitiveHit(Credentials, value.Text, box));
                }

                foreach (var rx in own)
                    foreach (Match m in rx.Matches(line.Text))
                        if (m.Length > 0 && !Covered(m.Index, m.Index + m.Length)) Add(CustomTerm, m.Index, m.Index + m.Length);
            }
            return hits;
        }

        private static Rect BoxOf(IEnumerable<OcrWord> words)
        {
            var box = Rect.Empty;
            foreach (var w in words) box.Union(w.Box);
            box.Inflate(3, 3);
            return box;
        }

        /// <summary>Die nächste Zeile rechts auf gleicher Höhe, höchstens 15 Zeilenhöhen entfernt.</summary>
        private static OcrLine RightOf(OcrLine label, List<OcrLine> lines)
        {
            var a = BoxOf(label.Words);
            return lines.Where(l => l != label && l.Words.Count > 0).Select(l => (Line: l, Box: BoxOf(l.Words)))
                .Where(o => o.Box.Left >= a.Right - 6 && o.Box.Left - a.Right < 15 * a.Height
                    && Math.Min(a.Bottom, o.Box.Bottom) - Math.Max(a.Top, o.Box.Top) > 0.5 * Math.Min(a.Height, o.Box.Height))
                .OrderBy(o => o.Box.Left).Select(o => o.Line).FirstOrDefault();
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
