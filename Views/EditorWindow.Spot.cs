using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Glut.Core;

namespace Glut.Views
{
    // Hervorheben (Rest abdunkeln) und Verkleinern
    public partial class EditorWindow
    {
        private const string SpotTag = "spot";
        private Path _dim;               // Abdunklung mit Löchern; direkt über dem Bild und unter allen Markierungen
        private List<Rect> _dimSpots = new();

        private static bool IsSpot(object el) => el is Rectangle r && SpotTag.Equals(r.Tag);

        /// <summary>Hervorgehobene Stellen liegen unter allen anderen Markierungen, damit diese anklickbar bleiben.</summary>
        private void AddMark(FrameworkElement el)
        {
            if (IsSpot(el)) Board.Children.Insert(Board.Children.IndexOf(BaseImage) + 1, el);
            else Board.Children.Add(el);
        }

        /// <summary>Gleicht die Abdunklung mit den hervorgehobenen Stellen ab, auch während des Ziehens.</summary>
        private void UpdateDim()
        {
            var spots = Board.Children.OfType<Rectangle>().Where(IsSpot).Select(r => new Rect(Canvas.GetLeft(r), Canvas.GetTop(r), r.Width, r.Height)).ToList();
            if (spots.Count == 0)
            {
                if (_dim != null) Board.Children.Remove(_dim);
                _dim = null;
                return;
            }
            var all = new Rect(0, 0, _base.PixelWidth, _base.PixelHeight);
            if (_dim != null && _dimSpots.SequenceEqual(spots) && _dim.Data.Bounds == all) return;
            if (_dim == null)
            {
                _dim = new Path { Fill = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)), IsHitTestVisible = false };
                Board.Children.Insert(Board.Children.IndexOf(BaseImage) + 1, _dim);
            }
            _dimSpots = spots;
            var holes = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var s in spots) holes.Children.Add(new RectangleGeometry(s));
            _dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), holes);
        }

        private void OnScaleMenu(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = BtnScale, Placement = PlacementMode.Bottom };
            foreach (var (label, width) in ScaleChoices(_base.PixelWidth))
            {
                var item = new MenuItem { Header = $"{label}  ·  {width} × {Math.Max(1, (int)Math.Round((double)_base.PixelHeight * width / _base.PixelWidth))}" };
                item.Click += (_, _) => ScaleToWidth(width);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        internal static List<(string Label, int Width)> ScaleChoices(int width)
        {
            var list = new List<(string, int)> { ("75 %", Math.Max(1, width * 3 / 4)), ("50 %", Math.Max(1, width / 2)) };
            foreach (int w in new[] { 1920, 1200, 800 })
                if (w < width) list.Add((Lang.T($"Breite {w} px", $"Width {w} px"), w));
            return list;
        }

        /// <summary>Verkleinert das Bild samt Markierungen. Rückgängig bringt die volle Auflösung zurück.</summary>
        internal void ScaleToWidth(int width)
        {
            CommitText();
            if (width < 1 || width >= _base.PixelWidth) return;
            Deselect();
            var flat = Flatten();
            int longest = Math.Max(flat.PixelWidth, flat.PixelHeight);
            var small = Img.FitWithin(flat, Math.Max(1, (int)Math.Round((double)longest * width / flat.PixelWidth)));
            ReplaceBase(small, p => new Point(p.X * small.PixelWidth / flat.PixelWidth, p.Y * small.PixelHeight / flat.PixelHeight));
        }
    }
}