using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>Ergebnis der Texterkennung fürs Textfenster. <paramref name="Table"/>: derselbe Text mit Tabelle in Markdown, null = keine erkannt.</summary>
    public record RecognizedText(string Text, List<SensitiveHit> Known, string Table)
    {
        /// <summary>Die Zeilen der Tabelle mit ihrer Stelle im Bild, null = unbekannt.</summary>
        public List<TableRow> Rows { get; init; }

        /// <summary>Beim Zusammenfügen mehrerer Screenshots weggelassene doppelte Zeilen, null = nichts zusammengefügt.</summary>
        public int? Dropped { get; init; }

        /// <summary>So viele QR-Codes wurden gelesen.</summary>
        public int Codes { get; init; }

        /// <summary>Liest Text, Tabellen und QR-Codes. Der Inhalt der Codes steht unter dem übrigen Text.</summary>
        public static async System.Threading.Tasks.Task<RecognizedText> ReadAsync(BitmapSource image)
        {
            var codes = await QrReader.ReadAsync(image);
            var read = From(QrReader.WithoutCodes(await Ocr.RecognizeTableAsync(image), codes), image);
            if (codes.Count == 0) return read;
            // Ist sonst nichts im Bild, soll der Inhalt ohne Zusatz in die Zwischenablage, z. B. als Link
            bool alone = codes.Count == 1 && string.IsNullOrWhiteSpace(read.Text);
            var found = alone ? codes[0].Text : string.Join("\r\n", codes.Select(c => Lang.T("QR-Code: ", "QR code: ") + c.Text));
            string With(string text) => string.IsNullOrWhiteSpace(text) ? found : text + "\r\n\r\n" + found;
            return read with { Text = With(read.Text), Table = read.Table == null ? null : With(read.Table), Codes = codes.Count };
        }

        /// <param name="image">Das gelesene Bild; darin sucht Glut nach Gitterlinien.</param>
        public static RecognizedText From(List<OcrLine> lines, BitmapSource image = null)
        {
            var known = Ocr.FindSensitive(lines);
            var table = OcrTable.Find(lines, image);
            if (table != null) known = known.Concat(table.CellHits(known)).ToList();
            return new RecognizedText(Ocr.ToText(lines), known, table?.ToMarkdown()) { Rows = image == null ? null : table?.RowsFrom(image) };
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

        /// <summary>Zeilen mit Bildausschnitten. Leere Zellen bekommen den Platz, an dem etwas stehen müsste.</summary>
        internal List<TableRow> RowsFrom(BitmapSource image)
        {
            var columns = Enumerable.Range(0, _rows[0].Length).Select(c => BoxOf(_rows.SelectMany(r => r[c]))).ToArray();
            return _rows.Select(r =>
            {
                var row = BoxOf(r.SelectMany(c => c));
                return new TableRow(r.Select(TextOf).ToArray(), image, r.Select((cell, c) =>
                    cell.Count > 0 ? BoxOf(cell) : row.IsEmpty || columns[c].IsEmpty ? Rect.Empty : new Rect(columns[c].Left, row.Top, columns[c].Width, row.Height)).ToArray());
            }).ToList();
        }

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
                    if (newLine && IsSplitAddress(text.ToString(), w.Text)) { }
                    else if (newLine && last.Text.Length > 1 && last.Text[^1] == '-' && char.IsLetter(last.Text[^2]) && char.IsLetter(w.Text[0]))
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

        /// <summary>Lange Web- und Mail-Adressen brechen mitten im Wort um: „http://www.muster-“ + „bau.de“.</summary>
        private static bool IsSplitAddress(string before, string next)
        {
            var start = before[(before.LastIndexOf(' ') + 1)..];
            if (!start.Contains("://") && !start.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && !start.Contains('@')) return false;
            return "-/._".Contains(start[^1]) || Regex.IsMatch(next, @"^[\w\-]*[./][\w\-./]*\w/?$");
        }

        private sealed record Segment(List<OcrWord> Words, double Left, double Right);

        /// <summary>Sucht die Tabelle im Bild. null, wenn die Wörter nicht wie eine Tabelle stehen.</summary>
        public static OcrTable Find(List<OcrLine> lines, BitmapSource image = null)
        {
            if (image != null && TableGrid.Find(image, lines.SelectMany(l => l.Words).ToList()) is { } grid && FromGrid(lines, grid) is { } drawn) return drawn;
            return FromGaps(lines);
        }

        /// <summary>Tabelle mit Gitterlinien: Jedes Wort gehört in das Feld, in dem es steht. Alles außerhalb bleibt normaler Text.</summary>
        private static OcrTable FromGrid(List<OcrLine> lines, TableGrid grid)
        {
            var rows = Enumerable.Range(0, grid.Y.Count - 1).Select(_ => Enumerable.Range(0, grid.X.Count - 1).Select(_ => new List<OcrWord>()).ToArray()).ToList();
            var before = new List<string>();
            var after = new List<string>();
            foreach (var line in lines)
            {
                var outside = new List<OcrWord>();
                foreach (var word in line.Words)
                {
                    if (grid.CellOf(word) is { } cell) rows[cell.Row][cell.Column].Add(word);
                    else outside.Add(word);
                }
                if (outside.Count > 0) (outside[0].Box.Top < grid.Y[0] ? before : after).Add(TextOf(outside));
            }
            foreach (var row in rows)
                for (int c = 0; c < row.Length; c++) row[c] = InReadingOrder(row[c]);

            rows = WithoutSheetHeaders(rows);
            rows = rows.SkipWhile(IsEmpty).Reverse().SkipWhile(IsEmpty).Reverse().ToList();
            if (rows.Count < 2) return null;
            var used = Enumerable.Range(0, rows[0].Length).Where(c => rows.Any(r => r[c].Count > 0)).ToList();
            if (used.Count < 2) return null;
            rows = rows.Select(r => r[used[0]..(used[^1] + 1)]).ToList();
            return new OcrTable(before, rows, after);
        }

        private static bool IsEmpty(List<OcrWord>[] row) => row.All(c => c.Count == 0);

        private static List<OcrWord> InReadingOrder(List<OcrWord> words)
        {
            var lines = new List<List<OcrWord>>();
            foreach (var w in words.OrderBy(w => w.Box.Top + w.Box.Height / 2))
            {
                var first = lines.Count > 0 ? lines[^1][0].Box : Rect.Empty;
                if (lines.Count > 0 && w.Box.Top + w.Box.Height / 2 < first.Bottom) lines[^1].Add(w);
                else lines.Add(new List<OcrWord> { w });
            }
            return lines.SelectMany(l => l.OrderBy(w => w.Box.Left)).ToList();
        }

        /// <summary>
        /// Lässt die Leisten A, B, C … und 1, 2, 3 … von Tabellenprogrammen weg, sie gehören nicht zum Inhalt. Weil Windows einzelne
        /// Zeichen oft überliest, genügt ein Teil davon; er muss aber zur Lage passen, damit keine echte Überschrift verloren geht.
        /// </summary>
        private static List<List<OcrWord>[]> WithoutSheetHeaders(List<List<OcrWord>[]> rows)
        {
            int letters = rows.FindIndex(r => r.Any(c => c.Count > 0));
            if (letters >= 0 && rows[letters][0].Count == 0 && IsLetterBar(rows[letters]))
            {
                var body = rows.Skip(letters + 1).ToList();
                var first = body.Select(r => TextOf(r[0])).Where(t => t.Length > 0).ToList();
                if (first.Count(t => int.TryParse(t, out _)) * 2 >= first.Count) return body.Select(r => r[1..]).ToList();
            }
            // Ohne Buchstabenleiste kann 1, 2, 3 auch eine echte Spalte sein. Die hätte aber oben eine Überschrift statt einer Zahl.
            var count = rows.Select(r => int.TryParse(TextOf(r[0]), out int n) ? n : -1).ToList();
            int steps = count.Zip(count.Skip(1), (a, b) => a > 0 && b == a + 1).Count(ok => ok);
            return count[0] > 0 && steps >= 2 && steps * 10 >= (rows.Count - 1) * 7 ? rows.Select(r => r[1..]).ToList() : rows;
        }

        /// <summary>Nur einzelne Buchstaben, die von Spalte zu Spalte weiterzählen. Ein einziger muss genau an seinem Platz stehen (C in der dritten Spalte).</summary>
        private static bool IsLetterBar(List<OcrWord>[] row)
        {
            var cells = row.Select((c, i) => (Text: TextOf(c), Column: i)).Where(c => c.Text.Length > 0).ToList();
            if (cells.Count == 0 || cells.Any(c => c.Text.Length > 2 || !c.Text.All(char.IsLetter))) return false;
            var start = cells.Where(c => c.Text.Length == 1).GroupBy(c => char.ToUpperInvariant(c.Text[0]) - c.Column).MaxBy(g => g.Count());
            if (start == null) return false;
            return start.Count() > 1 ? start.Count() * 2 >= cells.Count : cells.Count == 1 && start.Key == 'A' - 1;
        }

        /// <summary>Tabelle ohne Linien: Spalten ergeben sich aus den Abständen der Wörter.</summary>
        private static OcrTable FromGaps(List<OcrLine> lines)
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
            var table = new List<string> { ToMarkdown(Cells) };
            return string.Join("\r\n\r\n", new[] { _before, table, _after }.Where(p => p.Count > 0).Select(p => string.Join("\r\n", p)));
        }

        /// <summary>Nur die Tabelle. Umbrüche in einer Zelle würden sie zerreißen und werden zu Leerzeichen.</summary>
        public static string ToMarkdown(IReadOnlyList<string[]> rows)
        {
            static string Row(IEnumerable<string> cells) => "| " + string.Join(" | ", cells) + " |";
            static string Cell(string cell) => Escape(Regex.Replace(cell, @"\s*[\r\n\t]+\s*", " ").Trim());
            var lines = new List<string> { Row(rows[0].Select(Cell)), Row(rows[0].Select(_ => "---")) };
            lines.AddRange(rows.Skip(1).Select(r => Row(r.Select(Cell))));
            return string.Join("\r\n", lines);
        }

        private static readonly Regex Separator = new(@"^\|(\s*:?-{3,}:?\s*\|)+$");

        /// <summary>Eine Markdown-Tabelle im Text und wo sie steht.</summary>
        internal sealed record Located(int Start, int Length, List<string[]> Rows);

        /// <summary>Alle Markdown-Tabellen im Text. Gelesen wird der sichtbare Text, damit Korrekturen und ersetzte Daten auch in Excel gelten.</summary>
        internal static List<Located> Locate(string text)
        {
            var tables = new List<Located>();
            var rows = new List<string[]>();
            bool isTable = false;
            int start = 0, end = 0;
            for (int at = 0; at <= text.Length;)
            {
                int stop = text.IndexOf('\n', at);
                if (stop < 0) stop = text.Length;
                var line = text[at..stop].Trim();
                if (line.Length > 1 && line[0] == '|' && line[^1] == '|')
                {
                    if (rows.Count == 0 && !isTable) start = at;
                    end = stop > at && text[stop - 1] == '\r' ? stop - 1 : stop;
                    if (Separator.IsMatch(line)) isTable = true;
                    else rows.Add(Regex.Split(line[1..^1], @"(?<!\\)\|").Select(c => c.Trim().Replace("\\|", "|")).ToArray());
                }
                else Close();
                at = stop + 1;
            }
            Close();
            return tables;

            void Close()
            {
                if (isTable && rows.Count > 0) tables.Add(new Located(start, end - start, rows));
                rows = new List<string[]>();
                isTable = false;
            }
        }

        private static List<List<string[]>> Tables(string text) => Locate(text).Select(t => t.Rows).ToList();

        /// <summary>Tabellen mit Tabulatoren getrennt, so wie Excel sie beim Einfügen auf Zellen verteilt. null = keine Tabelle.</summary>
        public static string ToTabs(string text)
        {
            var tables = Tables(text);
            return tables.Count == 0 ? null : string.Join("\r\n\r\n", tables.Select(t => string.Join("\r\n", t.Select(r => string.Join("\t", r.Select(ForExcel))))));
        }

        /// <summary>
        /// Dieselben Tabellen als HTML. Excel und Google Tabellen nehmen beim Einfügen bevorzugt dieses Format:
        /// mit passenden Spaltenbreiten, Zeilenumbruch, fetter Kopfzeile und ohne verfälschte Telefonnummern.
        /// </summary>
        public static string ToHtml(string text)
        {
            var tables = Tables(text);
            if (tables.Count == 0) return null;
            var html = new System.Text.StringBuilder();
            foreach (var table in tables)
            {
                if (html.Length > 0) html.Append("<br>");
                html.Append("<table>");
                for (int c = 0; c < table.Max(r => r.Length); c++)
                    html.Append($"<col width={Math.Clamp(table.Max(r => c < r.Length ? r[c].Length : 0) * 7 + 12, 48, 300)}>");
                for (int i = 0; i < table.Count; i++)
                {
                    html.Append("<tr>");
                    foreach (var cell in table[i])
                        html.Append($"<td style='vertical-align:top;white-space:normal{(i == 0 ? ";font-weight:bold" : "")}{(MustStayText(cell) ? ";mso-number-format:\"\\@\"" : "")}'>{System.Net.WebUtility.HtmlEncode(cell)}</td>");
                    html.Append("</tr>");
                }
                html.Append("</table>");
            }
            return html.ToString();
        }

        /// <summary>HTML mit den Angaben, die das Zwischenablage-Format von Windows verlangt; die Positionen zählen in UTF-8-Bytes.</summary>
        internal static string ClipboardHtml(string html)
        {
            const string head = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
            const string open = "<html xmlns:x=\"urn:schemas-microsoft-com:office:excel\"><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->", close = "<!--EndFragment--></body></html>";
            int start = string.Format(head, 0, 0, 0, 0).Length, from = start + open.Length, to = from + System.Text.Encoding.UTF8.GetByteCount(html);
            return string.Format(head, start, to + close.Length, from, to) + open + html + close;
        }

        /// <summary>Was Excel sonst umrechnet: Telefonnummern (führende 0, +49), Formeln, lange Nummern und „1-5“ (würde zum Datum).</summary>
        private static bool MustStayText(string cell) =>
            StartsFormula(cell) || Regex.IsMatch(cell, @"^(0\d|\+\d)[\d\s/()\-]*$|^\d{12,}$|^\d{1,2}\s?[-/]\s?\d{1,4}$");

        private static bool StartsFormula(string cell) => cell.Length > 1 && "=@+-".Contains(cell[0]) && !Regex.IsMatch(cell, @"^[+\-]\s?[\d.,\s]+[%€$£]?$");

        /// <summary>Text aus einem Bild darf in Excel nicht als Formel laufen. Zahlen mit Vorzeichen bleiben Zahlen.</summary>
        private static string ForExcel(string cell)
        {
            cell = cell.Replace('\t', ' ');
            if (StartsFormula(cell)) cell = "'" + cell;
            return cell.Contains('"') ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;
        }
    }
}
