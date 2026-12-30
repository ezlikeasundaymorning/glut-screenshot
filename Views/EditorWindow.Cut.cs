using System;
using System.Windows;
using System.Windows.Input;
using Glut.Core;

namespace Glut.Views
{
    // Streifen herausschneiden und das Bild mit der Maus in andere Programme ziehen
    public partial class EditorWindow
    {
        private bool _cutSeam = true; // gestrichelte Linie an der Schnittstelle; mit Umschalt ohne

        /// <summary>Senkrecht gezogen = Zeilen über die ganze Breite, waagerecht gezogen = Spalten über die ganze Höhe.</summary>
        private Rect CutBand(Point a, Point b)
        {
            var r = RectOf(a, b);
            return CutsRows(a, b) ? new Rect(0, r.Y, _base.PixelWidth, r.Height) : new Rect(r.X, 0, r.Width, _base.PixelHeight);
        }

        private static bool CutsRows(Point a, Point b) => Math.Abs(b.Y - a.Y) >= Math.Abs(b.X - a.X);

        /// <summary>Nimmt den Streifen heraus und fügt den Rest zusammen. Markierungen werden dabei Teil des Bildes.</summary>
        private bool CutOut(Point a, Point b)
        {
            bool rows = CutsRows(a, b);
            var band = CutBand(a, b);
            var joined = rows ? Img.CutOut(Flatten(), true, (int)band.Top, (int)Math.Ceiling(band.Bottom), _cutSeam)
                : Img.CutOut(Flatten(), false, (int)band.Left, (int)Math.Ceiling(band.Right), _cutSeam);
            if (joined == null)
            {
                Toast.Show(Lang.T("Nicht herausgeschnitten", "Not cut out"), Lang.T("Vom Bild bliebe fast nichts übrig. Zieh über einen kleineren Streifen.", "Almost nothing would be left of the image. Drag across a smaller strip."), ToastKind.Error, 5);
                return false;
            }
            double from = rows ? Math.Max(0, (int)band.Top) : Math.Max(0, (int)band.Left), end = Math.Ceiling(rows ? band.Bottom : band.Right);
            ReplaceBase(joined, p =>
            {
                double at = rows ? p.Y : p.X;
                if (at >= from && at < end) return null; // die Klickstelle wurde mit herausgeschnitten
                if (at < from) return p;
                return rows ? new Point(p.X, p.Y - (end - from)) : new Point(p.X - (end - from), p.Y);
            });
            return true;
        }

        private Point? _dragOutFrom;
        private string _toolBefore = "arrow"; // Werkzeug vor „Ziehen“, kommt danach zurück

        /// <summary>„Ziehen“ ist eingeschaltet: Das Bild lässt sich greifen und in ein anderes Programm ziehen.</summary>
        internal bool DragReady => _tool == "drag";

        /// <summary>Zeigt am Bild und am Knopf, ob das Bild zum Greifen bereit ist.</summary>
        private void ShowDragReady()
        {
            DragBadge.Visibility = DragReady ? Visibility.Visible : Visibility.Collapsed;
            Zoomer.BorderBrush = (System.Windows.Media.Brush)FindResource(DragReady ? "Accent" : "Line");
            if (DragReady) BtnDrag.Style = (Style)FindResource("AccentButton");
            else BtnDrag.ClearValue(StyleProperty);
        }

        private bool _draggedFromButton; // der Klick nach dem Loslassen gehört noch zum Ziehen

        private void OnDragOutDown(object sender, MouseButtonEventArgs e)
        {
            _dragOutFrom = e.GetPosition(this);
            _draggedFromButton = false;
        }

        /// <summary>Gilt für den Knopf (gedrückt halten) und im Bereit-Modus für das Bild.</summary>
        private void OnDragOutMove(object sender, MouseEventArgs e)
        {
            if (_dragOutFrom is not Point from || e.LeftButton != MouseButtonState.Pressed || !DragOut.IsDrag(from, e.GetPosition(this))) return;
            _dragOutFrom = null;
            _draggedFromButton = sender == BtnDrag;
            e.Handled = true;
            try
            {
                CommitText();
                var flat = Flatten();
                App.Instance.SetLatest(flat, this);
                if (!DragOut.Start((DependencyObject)sender, new[] { (flat, _created) }, App.Instance.Settings)) return; // nicht angenommen → bleibt bereit
                _unsaved = false;
                if (DragReady) SelectTool(_toolBefore);
            }
            catch (Exception ex)
            {
                Log.Error("Herausziehen", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
        }

        /// <summary>Klick auf „Ziehen“: Bereit-Modus ein oder aus.</summary>
        internal void OnDragOutClick(object sender, RoutedEventArgs e)
        {
            bool dragged = _draggedFromButton;
            _draggedFromButton = false;
            _dragOutFrom = null;
            if (!dragged) SelectTool(DragReady ? _toolBefore : "drag");
        }
    }
}
