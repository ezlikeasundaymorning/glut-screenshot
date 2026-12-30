using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Glut.Core
{
    /// <summary>Ein Schritt einer Anleitung: Bild (als PNG gepackt, nur im Arbeitsspeicher), Klickstelle und Beschreibung.</summary>
    public sealed class GuideStep
    {
        public byte[] Png { get; set; } = Array.Empty<byte>();
        /// <summary>Klickstelle in Bildpixeln; null = nicht (mehr) im Bild.</summary>
        public Point? Click { get; set; }
        /// <summary>Soll die Klickstelle eingekreist werden?</summary>
        public bool ShowClick { get; set; } = true;
        public bool IsMarked => Click != null && ShowClick;
        public string Text { get; set; } = "";
        /// <summary>Angeklicktes Programm, für den Titelvorschlag.</summary>
        public string App { get; set; } = "";

        /// <summary>Das Bild ohne Klick-Markierung.</summary>
        public BitmapSource Load() => Decode(Png);

        public static BitmapSource Decode(byte[] png, int maxWidth = 0)
        {
            using var ms = new MemoryStream(png);
            BitmapSource frame = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            if (maxWidth > 0) frame = Img.FitWithin(frame, maxWidth);
            // Immer 96 dpi: 1 Bildpixel = 1 Einheit, wie überall in Glut
            var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var copy = BitmapSource.Create(conv.PixelWidth, conv.PixelHeight, 96, 96, PixelFormats.Bgra32, null, Img.Pixels(conv), conv.PixelWidth * 4);
            copy.Freeze();
            return copy;
        }

        /// <summary>Das Bild mit eingekreister Klickstelle. Geht auch außerhalb des UI-Threads.</summary>
        public byte[] MarkedPng()
        {
            if (!ShowClick || Click is not { } at) return Png;
            using var bmp = SKBitmap.Decode(Png);
            using (var canvas = new SKCanvas(bmp))
            {
                float r = Math.Clamp(Math.Min(bmp.Width, bmp.Height) / 32f, 16, 36), x = (float)at.X, y = (float)at.Y;
                using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = r / 3, Color = SKColors.White };
                using var ring = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = r / 5.5f, Color = new SKColor(0xF2, 0x6A, 0x00) };
                canvas.DrawCircle(x, y, r, edge); // weißer Rand: auch auf orangefarbenem Grund zu sehen
                canvas.DrawCircle(x, y, r, ring);
            }
            using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        /// <summary>Schwärzt Stellen dauerhaft im Bild.</summary>
        public void Redact(IEnumerable<Rect> boxes) => Png = Img.Encode(Img.FillBlack(Load(), boxes), "png");
    }

    /// <summary>Macht aus Schritten eine Datei (HTML oder PDF) oder Bilder und Text für eine KI.</summary>
    public static class Guide
    {
        /// <summary>So viele Bilder gehen höchstens an eine KI; bei mehr Schritten kommen mehrere in ein Bild.</summary>
        internal const int MaxImages = 8;
        internal const int MaxStepsToSend = MaxImages * Collage.MaxImages;

        // ================= HTML =================

        /// <summary>Eine einzelne Datei mit eingebetteten Bildern, ohne Skripte und ohne Internet.</summary>
        public static string ToHtml(string title, IReadOnlyList<GuideStep> steps)
        {
            var sb = new StringBuilder();
            string t = WebUtility.HtmlEncode(title);
            sb.Append($"<!DOCTYPE html>\n<html lang=\"{(Lang.IsEnglish ? "en" : "de")}\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>{t}</title>\n<style>\n");
            sb.Append("body{font:17px/1.5 'Segoe UI',system-ui,sans-serif;color:#222;background:#fff;max-width:960px;margin:0 auto;padding:32px 20px}\n");
            sb.Append("h1{font-size:30px;line-height:1.25;margin:0 0 28px}\nol{list-style:none;margin:0;padding:0;counter-reset:s}\n");
            sb.Append("li{counter-increment:s;margin:0 0 40px;break-inside:avoid}\nli p{margin:0 0 12px;padding-left:46px;min-height:32px;position:relative;white-space:pre-wrap;overflow-wrap:anywhere}\n");
            sb.Append("li p::before{content:counter(s);position:absolute;left:0;top:-2px;width:32px;height:32px;border-radius:50%;background:#F28C28;color:#1E1F1C;font-weight:600;text-align:center;line-height:32px}\n");
            sb.Append("img{max-width:100%;height:auto;border:1px solid #ccc;border-radius:4px}\n</style>\n</head>\n<body>\n");
            sb.Append($"<h1>{t}</h1>\n<ol>\n");
            for (int i = 0; i < steps.Count; i++)
                sb.Append($"<li>\n<p>{WebUtility.HtmlEncode(steps[i].Text)}</p>\n<img alt=\"{Lang.T("Schritt", "Step")} {i + 1}\" src=\"data:image/png;base64,{Convert.ToBase64String(steps[i].MarkedPng())}\">\n</li>\n");
            return sb.Append("</ol>\n</body>\n</html>\n").ToString();
        }

        // ================= PDF =================

        /// <summary>A4-Seiten mit durchsuchbarem Text. Ein Schritt bleibt immer mit seinem Bild zusammen.</summary>
        public static byte[] ToPdf(string title, IReadOnlyList<GuideStep> steps)
        {
            const float pageW = 595, pageH = 842, margin = 42, width = pageW - 2 * margin, bottom = pageH - 50, indent = 34;
            using var ms = new MemoryStream();
            using var normal = SKTypeface.FromFamilyName("Segoe UI");
            using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
            using var ink = new SKPaint { IsAntialias = true, Color = new SKColor(0x22, 0x22, 0x22) };
            using var gray = new SKPaint { IsAntialias = true, Color = new SKColor(0x77, 0x77, 0x77) };
            using var orange = new SKPaint { IsAntialias = true, Color = new SKColor(0xF2, 0x8C, 0x28) };
            using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.75f, Color = new SKColor(0xCC, 0xCC, 0xCC) };
            var info = SKDocumentPdfMetadata.Default;
            info.Title = title;
            using (var doc = SKDocument.CreatePdf(ms, info))
            {
                int page = 0;
                float y = 0;
                SKCanvas canvas = null;
                void NewPage()
                {
                    if (canvas != null) doc.EndPage();
                    canvas = doc.BeginPage(pageW, pageH);
                    page++;
                    var no = page.ToString();
                    DrawText(canvas, no, pageW - margin - Measure(no, normal, 9), pageH - 24, normal, 9, gray);
                    y = margin;
                }
                NewPage();
                foreach (var l in Wrap(title, bold, 20, width))
                {
                    if (y + 27 > bottom) NewPage();
                    DrawText(canvas, l, margin, y + 20, bold, 20, ink);
                    y += 27;
                }
                y += 12;

                for (int i = 0; i < steps.Count; i++)
                {
                    using var image = SKImage.FromEncodedData(steps[i].MarkedPng());
                    var lines = Wrap(steps[i].Text, normal, 11.5f, width - indent);
                    float textH = Math.Max(24, lines.Count * 16);
                    // Höchstens Originalgröße (96 dpi) und so hoch, dass alles auf eine Seite passt
                    float room = Math.Max(120, bottom - margin - Math.Min(textH, 480) - 14);
                    float scale = Math.Min(0.75f, Math.Min(width / image.Width, Math.Min(room, 560) / image.Height));
                    float w = image.Width * scale, h = image.Height * scale;
                    if (y > margin && y + textH + 8 + h > bottom) NewPage();

                    var number = (i + 1).ToString();
                    canvas.DrawCircle(margin + 11, y + 11, 11, orange);
                    DrawText(canvas, number, margin + 11 - Measure(number, bold, 10.5f) / 2, y + 14.8f, bold, 10.5f, ink);
                    float top = y;
                    foreach (var l in lines)
                    {
                        if (y + 16 > bottom) { NewPage(); top = y; }
                        DrawText(canvas, l, margin + indent, y + 15, normal, 11.5f, ink);
                        y += 16;
                    }
                    y = Math.Max(y, top + 24) + 8;
                    if (y + h > bottom) NewPage(); // nur nach sehr langem Text
                    var box = new SKRect(margin, y, margin + w, y + h);
                    canvas.DrawImage(image, box, new SKSamplingOptions(SKFilterMode.Linear));
                    canvas.DrawRect(box, line);
                    y += h + 26;
                }
                doc.EndPage();
                doc.Close();
            }
            return ms.ToArray();
        }

        /// <summary>Teilt den Text dort, wo die Schrift ein Zeichen nicht kennt (z. B. Kyrillisch bleibt, Chinesisch braucht eine andere).</summary>
        private static IEnumerable<(string Text, SKTypeface Face)> Runs(string text, SKTypeface face)
        {
            var sb = new StringBuilder();
            var current = face;
            foreach (var rune in text.EnumerateRunes())
            {
                var need = face.GetGlyph(rune.Value) != 0 ? face : SKFontManager.Default.MatchCharacter(rune.Value) ?? face;
                if (need.FamilyName != current.FamilyName && sb.Length > 0) { yield return (sb.ToString(), current); sb.Clear(); }
                current = need;
                sb.Append(rune.ToString());
            }
            if (sb.Length > 0) yield return (sb.ToString(), current);
        }

        private static float Measure(string text, SKTypeface face, float size)
        {
            float w = 0;
            foreach (var (part, f) in Runs(text, face))
            {
                using var font = new SKFont(f, size);
                w += font.MeasureText(part);
            }
            return w;
        }

        private static void DrawText(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKPaint paint)
        {
            foreach (var (part, f) in Runs(text, face))
            {
                using var font = new SKFont(f, size) { Subpixel = true };
                canvas.DrawText(part, x, y, font, paint);
                x += font.MeasureText(part);
            }
        }

        internal static List<string> Wrap(string text, SKTypeface face, float size, float width)
        {
            var lines = new List<string>();
            foreach (var paragraph in (text ?? "").Replace("\r\n", "\n").Replace('\t', ' ').Split('\n'))
            {
                var line = "";
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var rest = word;
                    var joined = line.Length == 0 ? rest : line + " " + rest;
                    if (Measure(joined, face, size) <= width) { line = joined; continue; }
                    if (line.Length > 0) lines.Add(line);
                    while (rest.Length > 1 && Measure(rest, face, size) > width) // z. B. eine lange Web-Adresse
                    {
                        int n = rest.Length - 1;
                        while (n > 1 && Measure(rest[..n], face, size) > width) n--;
                        if (char.IsHighSurrogate(rest[n - 1]) && n > 1) n--;
                        lines.Add(rest[..n]);
                        rest = rest[n..];
                    }
                    line = rest;
                }
                lines.Add(line);
            }
            return lines;
        }

        // ================= An eine KI =================

        /// <summary>Höchstens <see cref="MaxImages"/> Bilder. Bei mehr Schritten stehen bis zu vier mit Nummer in einem Bild.</summary>
        public static List<BitmapSource> ToImages(IReadOnlyList<GuideStep> steps)
        {
            if (steps.Count > MaxStepsToSend) throw new ArgumentException("Zu viele Schritte", nameof(steps));
            if (steps.Count <= MaxImages) return steps.Select(s => GuideStep.Decode(s.MarkedPng())).ToList();
            int perImage = (steps.Count + MaxImages - 1) / MaxImages;
            return steps.Select((s, i) => (Step: s, Number: i + 1)).Chunk(perImage)
                .Select(group => Collage.Compare(group.Select(g => (GuideStep.Decode(g.Step.MarkedPng(), 1568), Lang.T($"Schritt {g.Number}", $"Step {g.Number}"))).ToList()))
                .ToList();
        }

        public static string ToPrompt(string title, IReadOnlyList<GuideStep> steps, string prompt)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.IsNullOrWhiteSpace(prompt)
                ? Lang.T("Schreibe aus diesen aufgezeichneten Schritten eine klare, leicht verständliche Anleitung:", "Turn these recorded steps into a clear, easy-to-follow guide:")
                : prompt.TrimEnd());
            sb.AppendLine().AppendLine(title);
            for (int i = 0; i < steps.Count; i++) sb.AppendLine($"{i + 1}. {steps[i].Text.Trim()}");
            sb.AppendLine().Append(steps.Count <= MaxImages
                ? Lang.T("Die Bilder zeigen die Schritte in dieser Reihenfolge.", "The images show the steps in this order.")
                : Lang.T("Über jedem Screenshot steht die Schrittnummer.", "The step number is above each screenshot."));
            if (steps.Any(s => s.IsMarked)) sb.Append(Lang.T(" Ein orangefarbener Kreis zeigt die Klickstelle.", " The orange circle marks the click."));
            return sb.ToString();
        }
    }
}
