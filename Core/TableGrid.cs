using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>
    /// Gitterlinien einer Tabelle im Bild (Excel, Google Tabellen, viele Webseiten). Sie trennen Spalten auch dort,
    /// wo der Text fast aneinanderstößt, und grenzen die Tabelle von Menüs, Adressleiste und Taskleiste ab.
    /// </summary>
    /// <param name="X">Spaltengrenzen von links nach rechts.</param>
    /// <param name="Y">Zeilengrenzen von oben nach unten.</param>
    public sealed record TableGrid(List<double> X, List<double> Y)
    {
        /// <summary>Strich im Bild: At = Lage quer zum Strich, From/To = Anfang und Ende.</summary>
        private readonly record struct Stroke(int At, int From, int To);

        private const int Contrast = 9;     // Google Tabellen zeichnet sehr hell: #E1E1E1 auf Weiß
        private const int MaxGap = 4;       // so weit darf ein Strich unterbrochen sein, z. B. durch einen Buchstaben
        private const int MinLength = 36;   // länger als Buchstaben
        private const int MaxStrokes = 6000; // Fotos liefern sehr viele Striche, dort gibt es keine Tabelle

        /// <summary>Findet das Gitter mit den meisten gefüllten Zellen. null, wenn das Bild keins enthält.</summary>
        public static TableGrid Find(BitmapSource image, IReadOnlyCollection<OcrWord> words)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            if (w < 60 || h < 40 || words.Count < 4) return null;
            var gray = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
            var px = new byte[w * h];
            gray.CopyPixels(px, w, 0);

            var vertical = Strokes(px, w, h, across: 1, along: w);
            var horizontal = Strokes(px, h, w, across: w, along: 1);
            if (vertical.Count < 2 || horizontal.Count < 2 || vertical.Count > MaxStrokes || horizontal.Count > MaxStrokes) return null;

            return Connected(vertical, horizontal)
                .Select(g => From(g.Vertical, g.Horizontal))
                .Where(g => g != null)
                .Select(g => (Grid: g, Filled: g.FilledCells(words)))
                .Where(g => g.Filled >= 4)
                .OrderByDescending(g => g.Filled)
                .FirstOrDefault().Grid;
        }

        /// <summary>Sucht dünne Striche: Punkte, die sich von beiden Seiten in dieselbe Richtung abheben.</summary>
        /// <param name="size">Ausdehnung quer zum Strich.</param>
        /// <param name="length">Ausdehnung entlang des Strichs.</param>
        private static List<Stroke> Strokes(byte[] px, int size, int length, int across, int along)
        {
            var found = new List<Stroke>();
            for (int a = 1; a < size - 1; a++)
            {
                int from = -1, last = -1;
                for (int l = 0; l < length; l++)
                {
                    int i = a * across + l * along;
                    int c = px[i];
                    bool on = false;
                    for (int d = 1; d <= 3 && !on && a - d >= 0 && a + d < size; d++)
                    {
                        int left = c - px[i - d * across], right = c - px[i + d * across];
                        on = left <= -Contrast && right <= -Contrast || left >= Contrast && right >= Contrast;
                    }
                    if (!on) continue;
                    if (from >= 0 && l - last > MaxGap)
                    {
                        if (last - from >= MinLength) found.Add(new Stroke(a, from, last));
                        from = l;
                    }
                    else if (from < 0) from = l;
                    last = l;
                }
                if (from >= 0 && last - from >= MinLength) found.Add(new Stroke(a, from, last));
                if (found.Count > MaxStrokes) break;
            }
            return found;
        }

        /// <summary>Fasst Striche zusammen, die sich kreuzen oder berühren. Rahmen von Knöpfen bleiben so eigene Gruppen.</summary>
        private static IEnumerable<(List<Stroke> Vertical, List<Stroke> Horizontal)> Connected(List<Stroke> vertical, List<Stroke> horizontal)
        {
            var parent = Enumerable.Range(0, vertical.Count + horizontal.Count).ToArray();
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            const int near = 4;
            for (int v = 0; v < vertical.Count; v++)
                for (int o = 0; o < horizontal.Count; o++)
                {
                    var (a, b) = (vertical[v], horizontal[o]);
                    if (a.At >= b.From - near && a.At <= b.To + near && b.At >= a.From - near && b.At <= a.To + near)
                        parent[Root(v)] = Root(vertical.Count + o);
                }
            return Enumerable.Range(0, parent.Length).GroupBy(Root)
                .Select(g => (g.Where(i => i < vertical.Count).Select(i => vertical[i]).ToList(), g.Where(i => i >= vertical.Count).Select(i => horizontal[i - vertical.Count]).ToList()))
                .Where(g => g.Item1.Count > 1 && g.Item2.Count > 1);
        }

        private static TableGrid From(List<Stroke> vertical, List<Stroke> horizontal)
        {
            var x = Lines(vertical, horizontal);
            var y = Lines(horizontal, vertical);
            return x.Count >= 3 && y.Count >= 3 ? new TableGrid(x, y) : null;
        }

        /// <summary>Lage der durchgehenden Linien. Kurze Striche innerhalb einer Zelle zählen nicht.</summary>
        private static List<double> Lines(List<Stroke> strokes, List<Stroke> crossing)
        {
            var groups = new List<List<Stroke>>();
            foreach (var s in strokes.OrderBy(s => s.At))
            {
                if (groups.Count > 0 && s.At - groups[^1][^1].At <= 3) groups[^1].Add(s);
                else groups.Add(new List<Stroke> { s });
            }
            var lines = groups.Select(g => (At: g.Average(s => s.At), Length: Covered(g))).ToList();
            double longest = lines.Max(l => l.Length);
            var at = lines.Where(l => l.Length >= 0.4 * longest).Select(l => l.At).ToList();
            // Der Rand fehlt oft, weil knapp ausgeschnitten wurde: dann enden dort die querenden Linien
            const int edge = 12;
            double first = crossing.Min(c => c.From), last = crossing.Max(c => c.To);
            if (at[0] - first > edge) at.Insert(0, first);
            if (last - at[^1] > edge) at.Add(last);
            return at;
        }

        private static int Covered(List<Stroke> strokes)
        {
            int sum = 0, end = int.MinValue;
            foreach (var s in strokes.OrderBy(s => s.From))
            {
                if (s.To <= end) continue;
                sum += s.To - Math.Max(s.From, end);
                end = s.To;
            }
            return sum;
        }

        /// <summary>Zeile und Spalte eines Worts, null = außerhalb.</summary>
        public (int Row, int Column)? CellOf(OcrWord word)
        {
            double x = word.Box.Left + word.Box.Width / 2, y = word.Box.Top + word.Box.Height / 2;
            if (x <= X[0] || x >= X[^1] || y <= Y[0] || y >= Y[^1]) return null;
            return (Y.FindLastIndex(v => v <= y), X.FindLastIndex(v => v <= x));
        }

        /// <summary>Felder, in denen Schrift zu sehen ist, aber kein Wort erkannt wurde. Kurze Einträge wie „CA“ oder „7“ übersieht Windows oft.</summary>
        public List<Int32Rect> MissedCells(BitmapSource image, IEnumerable<OcrWord> words)
        {
            var known = words.Select(CellOf).Where(c => c != null).Select(c => c.Value).ToHashSet();
            var missed = new List<Int32Rect>();
            var gray = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
            for (int r = 0; r < Y.Count - 1; r++)
                for (int c = 0; c < X.Count - 1; c++)
                {
                    if (known.Contains((r, c))) continue;
                    // Etwas Abstand, damit die Linien selbst nicht als Schrift zählen
                    var cell = Img.Clamp(image, new Int32Rect((int)X[c] + 3, (int)Y[r] + 3, (int)(X[c + 1] - X[c]) - 5, (int)(Y[r + 1] - Y[r]) - 5));
                    if (cell.Width < 8 || cell.Height < 8) continue;
                    var px = new byte[cell.Width * cell.Height];
                    gray.CopyPixels(cell, px, cell.Width, 0);
                    int back = px.GroupBy(p => p).MaxBy(g => g.Count()).Key;
                    if (px.Count(p => Math.Abs(p - back) > 60) >= 6) missed.Add(cell);
                }
            return missed;
        }

        /// <summary>Zahl der Zellen mit Text; 0, wenn es eher ein Fensterrahmen mit Fließtext ist.</summary>
        private int FilledCells(IEnumerable<OcrWord> words)
        {
            var cells = words.Select(CellOf).Where(c => c != null).GroupBy(c => c.Value).ToList();
            if (cells.Count == 0 || cells.Max(c => c.Count()) > 80) return 0;
            bool isTable = cells.Select(c => c.Key.Row).Distinct().Count() > 1 && cells.Select(c => c.Key.Column).Distinct().Count() > 1;
            return isTable ? cells.Count : 0;
        }
    }
}
