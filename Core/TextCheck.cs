using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace Glut.Core
{
    /// <summary>Eine sensible Stelle in einem Text (Zeichenbereich).</summary>
    public record TextHit(string Kind, int Start, int End);

    /// <summary>Sucht sensible Stellen in reinem Text und ersetzt sie durch Platzhalter wie „[E-Mail]“.</summary>
    public static class TextCheck
    {
        private static string Placeholder(string kind) => $"[{Lang.Kind(kind)}]";

        /// <summary>
        /// Nutzt dieselben Regeln wie die Prüfung im Bild und trifft wie dort immer ganze Wörter.
        /// <paramref name="known"/>: Funde aus dem Bild. Dort sieht Glut auch Werte, die neben ihrer Beschriftung stehen;
        /// im reinen Text ist diese Anordnung verloren.
        /// </summary>
        public static List<TextHit> Find(string text, IEnumerable<SensitiveHit> known = null, IEnumerable<string> terms = null)
        {
            // Jedes Wort bekommt ein Kästchen, aus dessen Lage sich die Zeichenposition zurückrechnen lässt
            const int step = 10;
            var lines = new List<OcrLine>();
            var allWords = new List<(int Start, int End)>();
            foreach (Match l in Regex.Matches(text, @"[^\r\n]+"))
            {
                var words = new List<OcrWord>();
                foreach (Match w in Regex.Matches(l.Value, @"\S+"))
                {
                    int at = l.Index + w.Index;
                    allWords.Add((at, at + w.Length));
                    words.Add(new OcrWord(w.Value, new Rect((double)at * step, lines.Count * 100.0, w.Length * step, 20)));
                }
                if (words.Count > 0) lines.Add(new OcrLine(string.Join(" ", words.Select(w => w.Text)), words));
            }

            var found = Ocr.FindSensitive(lines, terms)
                .Select(h => new TextHit(h.Kind, (int)Math.Round((h.Box.Left + 3) / step), (int)Math.Round((h.Box.Right - 3) / step))).ToList();

            foreach (var k in (known ?? Array.Empty<SensitiveHit>()).Where(k => k.Value.Count(char.IsLetterOrDigit) >= 3))
                for (int i = text.IndexOf(k.Value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(k.Value, i + k.Value.Length, StringComparison.Ordinal))
                {
                    int s = i, e = i + k.Value.Length;
                    var touched = allWords.Where(w => w.Start < e && w.End > s).ToList();
                    found.Add(new TextHit(k.Kind, touched.Min(w => w.Start), touched.Max(w => w.End)));
                }

            // Schon eingesetzte Platzhalter sind kein Fund, sonst käme nach dem Ersetzen dieselbe Frage noch einmal
            var placeholders = new Regex(string.Join("|", Ocr.AllKinds.Select(k => Regex.Escape(Placeholder(k)))));
            var done = placeholders.Matches(text).Select(m => (Start: m.Index, End: m.Index + m.Length)).ToList();
            bool IsOpen(TextHit h) => Enumerable.Range(h.Start, h.End - h.Start)
                .Any(i => char.IsLetterOrDigit(text[i]) && !done.Any(d => i >= d.Start && i < d.End));

            var merged = new List<TextHit>();
            foreach (var h in found.Where(IsOpen).OrderBy(h => h.Start).ThenByDescending(h => h.End))
            {
                if (merged.Count > 0 && h.Start < merged[^1].End)
                    merged[^1] = merged[^1] with { End = Math.Max(merged[^1].End, h.End) };
                else merged.Add(h);
            }
            return merged.SelectMany(h => SplitAtCells(text, h)).ToList();
        }

        /// <summary>Ein Fund, der über Tabellenzellen reicht, wird je Zelle ersetzt; die Trennstriche bleiben stehen.</summary>
        private static IEnumerable<TextHit> SplitAtCells(string text, TextHit hit)
        {
            int from = text.LastIndexOf('\n', Math.Max(0, hit.Start - 1)) + 1;
            if (hit.Start == 0) from = 0;
            if (!text.AsSpan(from).TrimStart().StartsWith("|")) { yield return hit; yield break; }
            TextHit piece = null;
            foreach (Match w in Regex.Matches(text[hit.Start..hit.End], @"\S+"))
            {
                int s = hit.Start + w.Index, e = s + w.Length;
                if (w.Value == "|")
                {
                    if (piece != null) yield return piece;
                    piece = null;
                }
                else piece = piece == null ? hit with { Start = s, End = e } : piece with { End = e };
            }
            if (piece != null) yield return piece;
        }

        /// <summary>Ersetzt die Funde (nach Position sortiert, ohne Überschneidungen) durch Platzhalter.</summary>
        public static string Replace(string text, IReadOnlyList<TextHit> hits)
        {
            var sb = new StringBuilder();
            int at = 0;
            foreach (var h in hits)
            {
                sb.Append(text, at, h.Start - at).Append(Placeholder(h.Kind));
                at = h.End;
            }
            return sb.Append(text, at, text.Length - at).ToString();
        }

        /// <summary>
        /// Macht aus umbrochenen Zeilen Fließtext. Leerzeilen trennen weiter Absätze, und eine Silbentrennung
        /// am Zeilenende („Bild-“ + „schirm“) wird aufgelöst.
        /// </summary>
        public static string JoinLines(string text)
        {
            var paragraphs = Regex.Split(text.Replace("\r\n", "\n").Replace('\r', '\n'), @"\n[ \t]*(?:\n[ \t]*)+");
            return string.Join("\r\n\r\n", paragraphs.Select(p =>
            {
                p = Regex.Replace(p.Trim(), @"(?<=\p{L})-[ \t]*\n[ \t]*(?=\p{Ll})(?!(?:und|oder|and|or)\b)", "");
                return Regex.Replace(p, @"[ \t]*\n[ \t]*", " ");
            }).Where(p => p.Length > 0));
        }

        /// <summary>Begleittext und erkannter Text in einem Stück, so wie er ins Eingabefeld kommt.</summary>
        public static string WithPrompt(string prompt, string text) =>
            string.IsNullOrWhiteSpace(prompt) ? text : prompt.TrimEnd() + "\r\n\r\n" + text;
    }
}
