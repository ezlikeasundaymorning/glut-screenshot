using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    public enum ScrollStep { First, Same, Added, Up, Lost, Full, Unsure }

    /// <summary>
    /// Setzt Aufnahmen desselben Bereichs beim Herunterscrollen zu einem langen Bild zusammen.
    /// Jede Zeile wird in Spaltenblöcke geteilt; gesucht wird die Verschiebung, bei der die Blöcke zweier Aufnahmen übereinstimmen.
    /// Feste Kopf- und Fußzeilen sowie die Bildlaufleiste am rechten Rand werden dabei berücksichtigt.
    /// </summary>
    public sealed class ScrollStitcher
    {
        private const int Cols = 32;
        private const int ScrollBarPx = 30;     // rechter Rand, der beim Vergleichen nicht zählt
        private const double MinScore = 0.9;    // Rest: Mauszeiger-Effekte, blinkende Cursor, kleine Animationen
        private const double SameScore = 0.99;
        private const int MinRows = 8;
        /// <summary>Höchste Bildhöhe. WPF zeichnet größere Bilder nicht mehr zuverlässig in voller Schärfe.</summary>
        public const int MaxHeight = 16000;

        private sealed class Frame
        {
            public byte[] Pixels;
            public ulong[] Hash;  // Zeile * Cols + Spalte
            public bool[] Flat;   // Block hat nur eine Farbe, sagt also wenig über die Position
        }

        private int _w, _h, _cols;
        private Frame _last;
        private int _head, _foot;               // bestätigte feste Zeilen mit Inhalt oben und unten
        private int _pendingHead, _pendingFoot; // in der vorigen Aufnahme zum ersten Mal gesehen
        private readonly List<byte[]> _rows = new();

        public int Height => _rows.Count;
        public int Width => _w;

        public ScrollStep Add(BitmapSource image)
        {
            if (_last == null)
            {
                _w = image.PixelWidth; _h = image.PixelHeight;
                double block = (double)_w / Cols;
                _cols = Cols - Math.Min(Cols / 2, (int)Math.Ceiling(ScrollBarPx / block));
                _last = Analyze(image);
                AppendRows(_last, 0, _h);
                return ScrollStep.First;
            }
            if (image.PixelWidth != _w || image.PixelHeight != _h) throw new ArgumentException("Bildgröße hat sich geändert.");

            var cur = Analyze(image);
            if (Score(_last, cur, 0, 0, _h, 0) >= SameScore) { _pendingHead = _pendingFoot = 0; return ScrollStep.Same; }

            // Gleich gebliebene Zeilen oben und unten: feste Kopf-/Fußzeile (oder zufällig leere Fläche, das schadet nicht)
            int top = 0, bottom = 0;
            while (top < _h && RowEquals(_last, cur, top)) top++;
            if (top == _h) return ScrollStep.Same;
            while (bottom < _h - top && RowEquals(_last, cur, _h - 1 - bottom)) bottom++;

            // Eine halb gezeichnete Aufnahme (ein Teil alt, ein Teil neu) sieht aus wie eine große feste Kopf- oder Fußzeile
            // und würde Inhalt verdoppeln. Neue feste Zeilen zählen deshalb erst, wenn die nächste Aufnahme sie bestätigt.
            int head = top, foot = bottom;
            while (head > 0 && !HasContent(cur, head - 1)) head--;
            while (foot > 0 && !HasContent(cur, _h - foot)) foot--;
            bool confirmed = head <= Math.Max(_head, _pendingHead) && foot <= Math.Max(_foot, _pendingFoot);
            (_pendingHead, _pendingFoot) = (head, foot);
            if (!confirmed) return ScrollStep.Unsure;

            // Zweiter Versuch ohne feste Zeilen, dann mit ausgeblendetem oberen Teil: manche Kopfzeilen erscheinen erst beim Scrollen
            int skip = Math.Max(top, _h / 5);
            foreach (var (t, b) in new[] { (top, bottom), (0, 0), (skip, bottom), (skip, 0) })
            {
                int d = FindShift(_last, cur, t, b);
                if (d == 0) continue;
                if (_rows.Count + d > Limit) return ScrollStep.Full;
                _rows.RemoveRange(_rows.Count - b, b);
                AppendRows(cur, _h - b - d, _h);
                _last = cur;
                (_head, _foot, _pendingHead, _pendingFoot) = (head, foot, 0, 0);
                return ScrollStep.Added;
            }
            return FindShift(cur, _last, top, bottom) > 0 || FindShift(cur, _last, 0, 0) > 0 ? ScrollStep.Up : ScrollStep.Lost;
        }

        private int Limit => Math.Max(_h, Math.Min(MaxHeight, (int)(200_000_000L / (_w * 4L))));

        public BitmapSource Build()
        {
            int stride = _w * 4;
            var px = new byte[stride * _rows.Count];
            for (int y = 0; y < _rows.Count; y++) Buffer.BlockCopy(_rows[y], 0, px, y * stride, stride);
            var img = BitmapSource.Create(_w, _rows.Count, 96, 96, PixelFormats.Bgra32, null, px, stride);
            img.Freeze();
            return img;
        }

        private void AppendRows(Frame f, int from, int to)
        {
            int stride = _w * 4;
            for (int y = from; y < to; y++)
            {
                var row = new byte[stride];
                Buffer.BlockCopy(f.Pixels, y * stride, row, 0, stride);
                _rows.Add(row);
            }
        }

        private Frame Analyze(BitmapSource image)
        {
            var f = new Frame { Pixels = Img.Pixels(image), Hash = new ulong[_h * Cols], Flat = new bool[_h * Cols] };
            var px = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(f.Pixels.AsSpan());
            for (int y = 0; y < _h; y++)
                for (int c = 0; c < _cols; c++)
                {
                    int from = y * _w + (int)((long)c * _w / Cols), to = y * _w + (int)((long)(c + 1) * _w / Cols);
                    ulong hash = 14695981039346656037;
                    bool flat = true;
                    for (int i = from; i < to; i++)
                    {
                        hash = (hash ^ px[i]) * 1099511628211;
                        if (px[i] != px[from]) flat = false;
                    }
                    f.Hash[y * Cols + c] = hash;
                    f.Flat[y * Cols + c] = flat;
                }
            return f;
        }

        private bool RowEquals(Frame a, Frame b, int y)
        {
            for (int c = 0; c < _cols; c++)
                if (a.Hash[y * Cols + c] != b.Hash[y * Cols + c]) return false;
            return true;
        }

        private bool HasContent(Frame f, int y)
        {
            for (int c = 0; c < _cols; c++)
                if (!f.Flat[y * Cols + c]) return true;
            return false;
        }

        /// <summary>Um wie viele Zeilen ist der Inhalt von a nach b hochgerutscht? 0 = keine sichere Übereinstimmung.</summary>
        private int FindShift(Frame a, Frame b, int top, int bottom)
        {
            int best = 0;
            double bestScore = 0;
            int end = _h - bottom;
            for (int d = 1; d < end - top - 2 * MinRows; d++)
            {
                double s = Score(a, b, d, top, end - d, MinRows);
                if (s >= MinScore && s > bestScore) { best = d; bestScore = s; } // bei Gleichstand gewinnt die kleinste Verschiebung
            }
            return best;
        }

        /// <summary>Anteil übereinstimmender Blöcke zwischen a (um d verschoben) und b. Leere Fläche zählt nicht mit.</summary>
        private double Score(Frame a, Frame b, int d, int from, int to, int minRows)
        {
            int counted = 0, equal = 0, rows = 0;
            for (int y = from; y < to; y++)
            {
                int ia = (y + d) * Cols, ib = y * Cols;
                bool informative = false;
                for (int c = 0; c < _cols; c++)
                {
                    bool same = a.Hash[ia + c] == b.Hash[ib + c];
                    if (same && a.Flat[ia + c]) continue;
                    counted++;
                    if (same) { equal++; informative = true; }
                }
                if (informative) rows++;
                // Schon hoffnungslos: selbst wenn der ganze Rest passt, reicht es nicht mehr
                if (d > 0 && counted - equal > (1 - MinScore) * (counted + (to - y - 1) * _cols)) return 0;
            }
            if (rows < minRows) return 0;
            return counted == 0 ? 1 : (double)equal / counted;
        }
    }
}
