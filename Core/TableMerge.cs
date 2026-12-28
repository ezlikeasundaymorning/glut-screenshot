using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>Tabellenzeile mit der Stelle im Bild, aus der jede Zelle stammt. Damit lässt sich beim Korrigieren vergleichen.</summary>
    public sealed record TableRow(string[] Cells, BitmapSource Image, Rect[] Boxes);

    /// <summary>
    /// Verbindet Tabellen aus mehreren Screenshots, zum Beispiel eine lange Liste, durch die gescrollt wurde.
    /// Im Zweifel bleibt eine Zeile doppelt stehen: Das sieht man, eine fehlende nicht.
    /// </summary>
    public static class TableMerge
    {
        /// <summary>null, wenn die Tabellen nicht gleich viele Spalten haben. Dropped = weggelassene doppelte Zeilen.</summary>
        public static (List<TableRow> Rows, int Dropped)? Join(IReadOnlyList<List<TableRow>> tables)
        {
            if (tables.Count == 0 || tables.Any(t => t == null || t.Count == 0 || t[0].Cells.Length != tables[0][0].Cells.Length)) return null;
            var all = tables[0].ToList();
            int dropped = 0;
            foreach (var table in tables.Skip(1))
            {
                var next = table.ToList();
                if (Same(all[0], next[0]) >= 0.9) // die Kopfzeile steht in jedem Bild, wenn sie fixiert ist
                {
                    next.RemoveAt(0);
                    dropped++;
                }
                var (rows, cutEnd, cutStart) = Overlap(all, next);
                if (cutEnd) all.RemoveAt(all.Count - 1);
                int skip = rows + (cutStart ? 1 : 0);
                next.RemoveRange(0, skip);
                dropped += skip + (cutEnd ? 1 : 0);
                all.AddRange(next);
            }
            return (all, dropped);
        }

        /// <summary>
        /// Wie viele Zeilen am Ende von <paramref name="a"/> am Anfang von <paramref name="b"/> noch einmal stehen. Am Bildrand kann eine Zeile
        /// halb abgeschnitten sein; sie steht dann im anderen Bild vollständig und darf weg, sobald mindestens zwei Nachbarzeilen passen.
        /// </summary>
        private static (int Rows, bool CutEnd, bool CutStart) Overlap(List<TableRow> a, List<TableRow> b)
        {
            foreach (var (end, start) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
            {
                for (int k = Math.Min(a.Count - 1 - end, b.Count - start); k >= 1 + Math.Max(end, start); k--)
                {
                    if (end == 1 && b.Count <= start + k) continue; // die vollständige Fassung muss im zweiten Bild folgen
                    if (start == 1 && a.Count - 1 - end <= k) continue; // und die der ersten Zeile im ersten Bild davor stehen
                    var same = Enumerable.Range(0, k).Select(i => Same(a[a.Count - end - k + i], b[start + i])).ToList();
                    // Verschiedene Einträge ähneln sich oft stark (gleicher Ort, gleiche Branche). Eine einzelne Zeile muss deshalb genau stimmen.
                    if (k == 1 ? same[0] >= 1 : same.Min() >= 0.7 && same.Average() >= 0.9) return (k, end == 1, start == 1);
                }
            }
            return (0, false, false);
        }

        /// <summary>Anteil gleicher Zellen von 0 bis 1. Satzzeichen, Leerzeichen und Großschreibung zählen nicht, die verliest Windows oft.</summary>
        private static double Same(TableRow a, TableRow b)
        {
            int filled = 0, equal = 0;
            for (int c = 0; c < a.Cells.Length; c++)
            {
                string x = Plain(a.Cells[c]), y = Plain(b.Cells[c]);
                if (x.Length == 0 && y.Length == 0) continue;
                filled++;
                if (x == y) equal++;
            }
            return filled == 0 ? 0 : (double)equal / filled;
        }

        private static string Plain(string cell)
        {
            var plain = string.Concat(cell.Where(char.IsLetterOrDigit)).ToLowerInvariant();
            return plain.Length > 0 ? plain : cell.Trim(); // „-“ und „+“ sind verschieden
        }
    }
}
