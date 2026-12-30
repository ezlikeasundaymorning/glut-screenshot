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
            ReplaceBase(joined);
            return true;
        }

        private Point? _dragOutFrom;

        private void OnDragOutDown(object sender, MouseButtonEventArgs e) => _dragOutFrom = e.GetPosition(this);

        private void OnDragOutMove(object sender, MouseEventArgs e)
        {
            if (_dragOutFrom is not Point from || e.LeftButton != MouseButtonState.Pressed || !DragOut.IsDrag(from, e.GetPosition(this))) return;
            _dragOutFrom = null;
            e.Handled = true;
            try
            {
                var flat = Flatten();
                App.Instance.SetLatest(flat, this);
                if (DragOut.Start(BtnDrag, new[] { (flat, _created) }, App.Instance.Settings)) _unsaved = false;
            }
            catch (Exception ex)
            {
                Log.Error("Herausziehen", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
        }

        /// <summary>Nur geklickt statt gezogen: erklären, wie es geht.</summary>
        private void OnDragOutClick(object sender, RoutedEventArgs e)
        {
            if (_dragOutFrom == null) return; // das war das Ende eines Ziehens
            _dragOutFrom = null;
            Toast.Show(Lang.T("Herausziehen", "Drag out"), Lang.T("Halte die Maustaste auf diesem Knopf gedrückt und zieh das Bild in eine E-Mail, einen Chat oder einen Ordner.", "Hold the mouse button down on this button and drag the image into an email, a chat or a folder."), ToastKind.Info, 6);
        }
    }
}
