using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace Glut.Core
{
    /// <summary>Ergebnis der Texterkennung fürs Textfenster. <paramref name="Table"/>: derselbe Text mit Tabelle in Markdown, null = keine erkannt.</summary>
    public record RecognizedText(string Text, List<SensitiveHit> Known, string Table)
    {
        public static RecognizedText From(List<OcrLine> lines)
        {
            var known = Ocr.FindSensitive(lines);
            var table = OcrTable.Find(lines);
            if (table != null) known = known.Concat(table.CellHits(known)).ToList();
            return new RecognizedText(Ocr.ToText(lines), known, table?.ToMarkdown());
        }
    }

    /// <summary>
    /// Setzt Tabellen aus der Lage der Wörter zusammen. Die Windows-Texterkennung kennt keine Tabellen
    /// und liest sie oft Spalte für Spalte.
    /// </summary>
    public sealed class OcrTable
    {
        private readonly List<string> _before, _after;
        private readonly List<List<OcrWord>[]> _rows;

        private OcrTable(List<string> before, List<List<OcrWord>[]> rows, List<string> after) => (_before, _rows, _after) = (before, rows, after);

        internal List<string[]> Cells => _rows.Select(r => r.Select(TextOf).ToArray()).ToList();

        /// <summary>Wörter einer Zelle als Text. Am Zeilenumbruch getrennte Wörter werden verbunden: „Haupt-“ + „stadt“, aber „Baden-Württemberg“.</summary>
        private static string TextOf(IEnumerable<OcrWord> words)
        {
            var text = new System.Text.StringBuilder();
            OcrWord last = null;
            foreach (var w in words)
            {
                if (last != null)
                {
                    bool newLine = w.Box.Top + w.Box.Height / 2 > last.Box.Bottom;
                    if (newLine && last.Text.Length > 1 && last.Text[^1] == '-' && char.IsLetter(last.Text[^2]) && char.IsLetter(w.Text[0]))
                    {
                        if (char.IsLower(w.Text[0])) text.Length--;
                    }
                    else text.Append(' ');
                }
                text.Append(w.Text);
                last = w;
            }
            return text.ToString();
        }

        private sealed record Segment(List<OcrWord> Words, double Left, double Right);

        /// <summary>Sucht die Tabelle im Bild. null, wenn die Wörter nicht wie eine Tabelle stehen.</summary>
        public static OcrTable Find(List<OcrLine> lines)
        {
            var boxes = lines.Where(l => l.Words.Count > 0).Select(l => (Line: l, Box: BoxOf(l.Words))).OrderBy(l => l.Box.Top + l.Box.Height / 2).ToList();
            if (boxes.Count < 2) return null;
            double height = boxes.Select(b => b.Box.Height).OrderBy(h => h).ElementAt(boxes.Count / 2);

            // Zeilen: was sich in der Höhe mindestens zur Hälfte überdeckt, steht nebeneinander
            var rows = new List<(Rect First, List<OcrWord> Words)>();
            foreach (var (line, box) in boxes)
            {
                int at = rows.FindIndex(r => Math.Min(r.First.Bottom, box.Bottom) - Math.Max(r.First.Top, box.Top) > 0.5 * Math.Min(r.First.Height, box.Height));
                if (at < 0) rows.Add((box, line.Words.ToList()));
                else rows[at].Words.AddRange(line.Words);
            }

            // Jede Zeile an breiten Lücken teilen; ein normales Leerzeichen ist deutlich schmaler als die Zeilenhöhe
            var parts = rows.Select(r => Split(r.Words.OrderBy(w => w.Box.Left).ToList(), height)).ToList();
            int first = parts.FindIndex(p => p.Count > 1), last = parts.FindLastIndex(p => p.Count > 1);
            if (first < 0 || last == first) return null;
            var body = parts.GetRange(first, last - first + 1);
            var full = body.Where(p => p.Count > 1).ToList();


            // Spalten: übereinander liegende Stücke gehören zusammen. Überschriften über mehreren Spalten zählen dabei nicht mit.
            static bool Overlap(Segment a, Segment b) => a.Left < b.Right && b.Left < a.Right;
            bool Spans(Segment s, List<Segment> own) => full.Count(p => p != own && p.Count(o => Overlap(o, s)) > 1) * 2 > full.Count - 1;
            var columns = new List<(double Left, double Right)>();
            foreach (var s in full.SelectMany(p => p.Where(s => !Spans(s, p))).OrderBy(s => s.Left))
            {
                if (columns.Count > 0 && s.Left < columns[^1].Right) columns[^1] = (columns[^1].Left, Math.Max(columns[^1].Right, s.Right));
                else columns.Add((s.Left, s.Right));
            }
            if (columns.Count < 2) return null;

            int ColumnOf(Segment s)
            {
                int hit = columns.FindIndex(c => s.Left < c.Right && c.Left < s.Right);
                return hit >= 0 ? hit : Enumerable.Range(0, columns.Count).MinBy(i => Math.Min(Math.Abs(columns[i].Left - s.Right), Math.Abs(s.Left - columns[i].Right)));
            }
            List<OcrWord>[] CellsOf(List<Segment> p)
            {
                var row = columns.Select(_ => new List<OcrWord>()).ToArray();
                foreach (var s in p) row[ColumnOf(s)].AddRange(s.Words);
                return row;
            }

            // Umbrochene Zellen: Zeilen mit wenigen Zellen gehören zur nächsten gut gefüllten, wenn sie näher dran sind als eine normale Tabellenzeile
            double Middle(int i) => rows[i].First.Top + rows[i].First.Height / 2;
            var anchors = Enumerable.Range(first, body.Count).Where(i => CellsOf(parts[i]).Count(c => c.Count > 0) * 2 >= columns.Count && parts[i].Count > 1).ToList();
            var owner = Enumerable.Range(0, parts.Count).ToArray();
            if (anchors.Count > 2) // bei zweien lässt sich der Zeilenabstand nicht beurteilen
            {
                double pitch = anchors.Zip(anchors.Skip(1), (a, b) => Middle(b) - Middle(a)).OrderBy(d => d).ElementAt((anchors.Count - 1) / 2);
                double reach = Math.Min(0.75 * pitch, 4 * height);
                bool InOneColumn(Segment s) => columns.Count(c => s.Left < c.Right && c.Left < s.Right) == 1; // Fließtext reicht über mehrere
                for (int i = 0; i < parts.Count; i++)
                {
                    if (anchors.Contains(i) || !parts[i].All(InOneColumn)) continue;
                    int near = anchors.MinBy(a => Math.Abs(Middle(a) - Middle(i)));
                    if (Math.Abs(Middle(near) - Middle(i)) <= reach) owner[i] = near;
                }
            }
            // Über die erste und letzte Zeile hinaus zählt nur, was zu einer Tabellenzeile gehört
            var cells = Enumerable.Range(0, parts.Count).GroupBy(i => owner[i]).OrderBy(g => g.Key).Where(g => g.Key >= first && g.Key <= last).Select(g =>
            {
                var row = columns.Select(_ => new List<OcrWord>()).ToArray();
                foreach (var part in g.OrderBy(Middle).Select(i => CellsOf(parts[i])))
                    for (int c = 0; c < row.Length; c++) row[c].AddRange(part[c]);
                return row;
            }).ToList();
            if (cells.Count < 2 || cells.Count(r => r.Count(c => c.Count > 0) > 1) * 2 < cells.Count) return null; // z. B. Menüleiste oben, Statusleiste unten, dazwischen Fließtext
            if (cells.Sum(r => r.Count(c => c.Count > 0)) * 2 < cells.Count * columns.Count) return null; // fast leer: eher verstreuter Text

            List<string> Lines(Func<int, bool> where) => Enumerable.Range(0, parts.Count).Where(i => owner[i] == i && where(i)).Select(i => TextOf(parts[i].SelectMany(s => s.Words))).ToList();
            return new OcrTable(Lines(i => i < first), cells, Lines(i => i > last));
        }

        private static List<Segment> Split(List<OcrWord> words, double gap)
        {
            var segments = new List<Segment>();
            foreach (var w in words)
            {
                if (segments.Count > 0 && w.Box.Left - segments[^1].Right < gap)
                {
                    segments[^1].Words.Add(w);
                    segments[^1] = segments[^1] with { Right = Math.Max(segments[^1].Right, w.Box.Right) };
                }
                else segments.Add(new Segment(new List<OcrWord> { w }, w.Box.Left, w.Box.Right));
            }
            return segments;
        }

        private static Rect BoxOf(IEnumerable<OcrWord> words)
        {
            var box = Rect.Empty;
            foreach (var w in words) box.Union(w.Box);
            return box;
        }

        /// <summary>
        /// Teilt Funde auf die Zellen auf. Ein Fund kann über mehrere Zellen reichen und stünde dann
        /// in der Tabelle nicht mehr am Stück, wäre dort also nicht wiederzufinden.
        /// </summary>
        internal IEnumerable<SensitiveHit> CellHits(List<SensitiveHit> hits)
        {
            foreach (var hit in hits)
                foreach (var cell in _rows.SelectMany(r => r))
                {
                    var inside = cell.Where(w => hit.Box.Contains(new Point(w.Box.Left + w.Box.Width / 2, w.Box.Top + w.Box.Height / 2))).ToList();
                    if (inside.Count > 0) yield return new SensitiveHit(hit.Kind, Escape(TextOf(inside)), BoxOf(inside));
                }
        }

        // ================= Ausgabe =================

        private static string Escape(string cell) => cell.Replace("|", "\\|");

        /// <summary>Text mit Tabelle als Markdown; die erste Zeile wird zur Kopfzeile. Zeilen davor und danach bleiben normaler Text.</summary>
        public string ToMarkdown()
        {
            static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";
            var cells = Cells;
            var table = new List<string> { Row(cells[0].Select(Escape)), Row(cells[0].Select(_ => "---")) };
            table.AddRange(cells.Skip(1).Select(r => Row(r.Select(Escape))));
            return string.Join("\r\n\r\n", new[] { _before, table, _after }.Where(p => p.Count > 0).Select(p => string.Join("\r\n", p)));
        }

        private static readonly Regex Separator = new(@"^\|(\s*:?-{3,}:?\s*\|)+$");

        /// <summary>
        /// Alle Markdown-Tabellen im Text mit Tabulatoren getrennt, so wie Excel sie beim Einfügen auf Zellen verteilt.
        /// null = keine Tabelle. Gelesen wird der sichtbare Text, damit Korrekturen und ersetzte Daten auch in Excel gelten.
        /// </summary>
        public static string ToTabs(string text)
        {
            var tables = new List<string>();
            var rows = new List<string>();
            bool isTable = false;
            foreach (var line in text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Append(""))
            {
                if (line.Length > 1 && line[0] == '|' && line[^1] == '|')
                {
                    if (Separator.IsMatch(line)) isTable = true;
                    else rows.Add(string.Join("\t", Regex.Split(line[1..^1], @"(?<!\\)\|").Select(c => ForExcel(c.Trim().Replace("\\|", "|")))));
                    continue;
                }
                if (isTable && rows.Count > 0) tables.Add(string.Join("\r\n", rows));
                rows.Clear();
                isTable = false;
            }
            return tables.Count == 0 ? null : string.Join("\r\n\r\n", tables);
        }

        /// <summary>Text aus einem Bild darf in Excel nicht als Formel laufen. Zahlen mit Vorzeichen bleiben Zahlen.</summary>
        private static string ForExcel(string cell)
        {
            cell = cell.Replace('\t', ' ');
            if (cell.Length > 1 && "=@+-".Contains(cell[0]) && !Regex.IsMatch(cell, @"^[+\-]\s?[\d.,\s]+[%€$£]?$")) cell = "'" + cell;
            return cell.Contains('"') ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
        }
    }
}
