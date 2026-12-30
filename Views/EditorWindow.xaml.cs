using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Glut.Core;
using Path = System.Windows.Shapes.Path;

namespace Glut.Views
{
    public partial class EditorWindow : Window
    {
        private const string SuggestTag = "suggest";

        private BitmapSource _base;
        private string _tool = "arrow";
        private Brush _color;
        private int _size = 1;    // Strichstärke: 0 = fein, 1 = mittel, 2 = kräftig
        /// <summary>Stand des Editors: Bild plus Markierungen mit ihren Positionen (Verschieben ändert nur die Position).</summary>
        private sealed record State(BitmapSource Base, List<(UIElement El, double X, double Y)> Elements, Point? Click);
        private Point? _click; // Klickstelle eines Anleitungsschritts, im Editor nicht eingezeichnet
        private readonly Stack<State> _undo = new(), _redo = new();

        private FrameworkElement _selected; // im Werkzeug „verschieben“ angeklickte Markierung
        private Rectangle _selFrame;        // Rahmen um die Auswahl, gehört nicht zum Bild
        private Point _moveFrom;            // Position der Markierung beim Anfassen
        private bool _moving;
        private readonly List<Rectangle> _grips = new(); // Griffe der Auswahl, gehören nicht zum Bild
        private int _grip = -1;             // Griff, an dem gerade gezogen wird
        private Point _anchor;              // gegenüberliegende Ecke oder anderes Ende, bleibt beim Ziehen fest

        /// <summary>Endpunkte von Linie und Pfeil, damit sie sich später noch ändern lassen (steht im Tag des Pfads).</summary>
        private sealed record LineMark(bool Arrow, Point A, Point B);

        private Point? _dragStart;
        private FrameworkElement _preview;
        private PolyLineSegment _penLine;   // Freihand: wächst beim Ziehen
        private TextBox _editingText;
        private TextBlock _editingLabel;    // vorhandener Text, der gerade geändert wird (solange unsichtbar)
        private FrameworkElement _nudged;   // mit den Pfeiltasten bewegt: mehrere Schritte = einmal rückgängig

        private readonly List<(SensitiveHit Hit, Rectangle Rect)> _suggestions = new();
        private int? _reviewTemplate;   // gesetzt = das Bild wartet auf die Prüfung vor dem Senden
        private bool _checked;          // Prüfung auf sensible Daten ist für dieses Bild gelaufen
        private bool _unsaved;          // Markierungen, die noch nirgends gesichert sind

        private double _dpi = 1;  // physische Pixel pro WPF-Einheit
        private double _zoom = 1; // 1 = 100 % (1 Bildpixel = 1 Bildschirmpixel)
        private readonly DateTime _created = DateTime.Now;

        private static Dictionary<string, string> ToolNames => new()
        {
            ["arrow"] = Lang.T("pfeil", "arrow"), ["rect"] = Lang.T("rechteck", "rectangle"), ["ellipse"] = Lang.T("kreis", "ellipse"), ["line"] = Lang.T("linie", "line"), ["pen"] = Lang.T("freihand", "pen"), ["text"] = "text", ["marker"] = Lang.T("marker", "highlight"), ["spot"] = Lang.T("hervorheben", "spotlight"),
            ["pixel"] = Lang.T("verpixeln", "pixelate"), ["black"] = Lang.T("schwärzen", "redact"), ["crop"] = Lang.T("zuschneiden", "crop"), ["cut"] = Lang.T("herausschneiden", "cut out"),
            ["step"] = Lang.T("schritt", "step"), ["move"] = Lang.T("verschieben", "move"), ["drag"] = Lang.T("bereit zum ziehen", "ready to drag")
        };

        public EditorWindow(BitmapSource image, List<SensitiveHit> sensitive = null, int? reviewTemplateIndex = null, Action<BitmapSource, Point?> apply = null, Point? click = null)
        {
            _apply = apply;
            _click = click;
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            var ai = App.Instance.Ai;
            BtnClaude.Content = Lang.T($"An {ai.Name}", $"Send to {ai.Name}");
            BtnRedactSend.Content = Lang.T($"Schwärzen & an {ai.Name} senden", $"Redact & send to {ai.Name}");
            _color = ColOrange.Background;
            _reviewTemplate = reviewTemplateIndex ?? (sensitive != null ? -1 : null);
            _checked = sensitive != null;

            TabTitle.Text = $"screenshot_{_created:HH-mm-ss}.png";
            Title = $"Glut – {TabTitle.Text}";
            SetBase(image);
            Remember(image);
            if (_apply != null)
            {
                BtnApply.Visibility = Visibility.Visible;
                BtnClaude.Visibility = BtnClaudeMenu.Visibility = Visibility.Collapsed;
                TabTitle.Text = Lang.T("schritt der anleitung", "guide step");
                Title = Lang.T("Glut – Schritt bearbeiten", "Glut – edit step");
            }

            foreach (var tb in ToolPanel.Children.OfType<ToggleButton>())
                tb.Click += (s, _) => SelectTool((string)((ToggleButton)s).Tag);
            foreach (var sw in ((Panel)ColOrange.Parent).Children.OfType<RadioButton>())
            {
                sw.Checked += (s, _) => _color = ((RadioButton)s).Background;
                sw.Click += (s, _) => ChangeColor(((RadioButton)s).Background); // auch beim schon gewählten Feld
                if (sw.Background.ToString() == ColorId(App.Instance.Settings.EditorColor)) sw.IsChecked = true;
            }
            var sizes = SizePanel.Children.OfType<RadioButton>().ToList();
            foreach (var dot in sizes) dot.Click += (s, _) => ChangeSize(sizes.IndexOf((RadioButton)s));
            SetSize(App.Instance.Settings.EditorSize);
            SelectTool("arrow");

            Board.MouseLeftButtonDown += OnBoardDown;
            Board.MouseMove += OnBoardMove;
            Board.MouseLeftButtonUp += OnBoardUp;
            Board.LostMouseCapture += (_, _) => CancelDrag(); // z. B. Fensterwechsel mitten im Ziehen
            PreviewKeyDown += OnKey;
            Scroller.PreviewMouseWheel += OnWheel;
            Board.LayoutUpdated += (_, _) => UpdateDim();

            SourceInitialized += (_, _) =>
            {
                Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
                _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                SizeToImage();
            };
            Loaded += (_, _) =>
            {
                if (sensitive != null && sensitive.Count > 0) ShowSuggestions(sensitive);
                FitZoom();
                // Die Größe aus SizeToImage kommt erst nach „Loaded“ an, deshalb danach noch einmal genau anpassen
                Dispatcher.BeginInvoke(() => { GrowToImage(); FitZoom(); }, System.Windows.Threading.DispatcherPriority.Loaded);
                Activate();
            };
            DpiChanged += (_, e) => { _dpi = e.NewDpi.DpiScaleX; ApplyZoom(); };
        }

        // ================= Bild & Zoom =================

        private void SetBase(BitmapSource img)
        {
            _base = img;
            BaseImage.Source = img;
            BaseImage.Width = img.PixelWidth;
            BaseImage.Height = img.PixelHeight;
            Board.Width = img.PixelWidth;
            Board.Height = img.PixelHeight;
            UpdateStatus();
        }

        private void SizeToImage()
        {
            var wa = SystemParameters.WorkArea;
            double chromeW = 4 + 48 + 40, chromeH = 34 + 38 + 52 + 40 + 48;
            Width = Math.Clamp(_base.PixelWidth / _dpi + chromeW, MinWidth, wa.Width * 0.9);
            Height = Math.Clamp(_base.PixelHeight / _dpi + chromeH, MinHeight, wa.Height * 0.9);
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + (wa.Height - Height) / 2;
        }

        /// <summary>Werkzeugleiste und Hinweis brauchen je nach Breite mehrere Zeilen: um das fehlende Stück höher werden.</summary>
        private void GrowToImage()
        {
            UpdateLayout();
            double missing = _base.PixelHeight / _dpi + 56 - Scroller.ActualHeight;
            if (missing <= 0) return;
            var wa = SystemParameters.WorkArea;
            Height = Math.Max(Height, Math.Min(Height + missing, wa.Height * 0.9));
            Top = wa.Top + (wa.Height - Height) / 2;
        }

        private void FitZoom()
        {
            UpdateLayout();
            double availW = Math.Max(100, Scroller.ActualWidth - 56), availH = Math.Max(100, Scroller.ActualHeight - 56);
            double fit = Math.Min(availW * _dpi / _base.PixelWidth, availH * _dpi / _base.PixelHeight);
            _zoom = Math.Min(1, fit);
            ApplyZoom();
        }

        private void ApplyZoom()
        {
            // Immer ein neues Objekt: Ändert man nur die Werte, bleibt das Bild beim Öffnen manchmal in der alten Größe stehen
            Zoomer.LayoutTransform = new ScaleTransform(_zoom / _dpi, _zoom / _dpi);
            UpdateStatus();
            if (_selected == null) return;
            ShowSelectionHint();
            PlaceFrame(); // Griffe bleiben auf dem Bildschirm gleich groß
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            e.Handled = true;
            _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 0.1, 8);
            ApplyZoom();
        }

        private void UpdateStatus()
        {
            if (StatusText == null || _base == null) return;
            StatusText.Text = $"{_base.PixelWidth} × {_base.PixelHeight} px · {Math.Round(_zoom * 100)} % · {ToolNames.GetValueOrDefault(_tool, _tool)}";
            StatusText.ToolTip = Lang.T("Strg+Mausrad = Zoom, Strg+0 = 100 %", "Ctrl+mouse wheel = zoom, Ctrl+0 = 100 %");
        }

        private void MarkDirty()
        {
            DirtyMark.Visibility = Visibility.Visible;
            _unsaved = true;
        }

        internal bool HasUnsavedChanges => _unsaved;

        /// <summary>Gesetzt, wenn das Bild zu einer Anleitung gehört: „Übernehmen“ gibt es dorthin zurück.</summary>
        private readonly Action<BitmapSource, Point?> _apply;

        /// <summary>Bilder einer Anleitung kommen nicht in den Verlauf, sonst könnte Claude sie abrufen.</summary>
        private void Remember(BitmapSource img)
        {
            if (_apply == null) App.Instance?.SetLatest(img, this);
        }

        private void OnApply(object sender, RoutedEventArgs e) => Apply();

        internal void Apply()
        {
            if (HasOpenFindings)
            {
                Toast.Show(Lang.T("Noch nicht übernommen", "Not applied yet"), Lang.T("Entscheide zuerst in der Leiste, ob die markierten Stellen geschwärzt werden.", "First decide in the bar whether the marked items should be redacted."), ToastKind.Error, 6);
                return;
            }
            _apply(Flatten(), _click);
            _unsaved = false;
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            CommitText();
            if (_apply != null)
            {
                if (_unsaved && !App.Instance.SuppressPrompts)
                {
                    var take = MessageBox.Show(this, Lang.T("Änderungen in die Anleitung übernehmen?", "Apply your changes to the guide?"), "Glut", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                    if (take == MessageBoxResult.Cancel) e.Cancel = true;
                    else if (take == MessageBoxResult.Yes) _apply(Flatten(), _click);
                }
                base.OnClosing(e);
                return;
            }
            if (_unsaved && !App.Instance.SuppressPrompts)
            {
                var answer = MessageBox.Show(this, Lang.T("Deine Markierungen sind noch nicht gespeichert, kopiert oder gesendet.\n\nJetzt speichern?", "Your annotations have not been saved, copied or sent yet.\n\nSave them now?"),
                    "Glut", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                if (answer == MessageBoxResult.Cancel) e.Cancel = true;
                else if (answer == MessageBoxResult.Yes)
                {
                    try { Save(null); }
                    catch (Exception ex) { e.Cancel = true; Toast.Show(Lang.T("Nicht gespeichert", "Not saved"), ex.Message, ToastKind.Error, 6); }
                }
            }
            base.OnClosing(e);
            if (!e.Cancel) App.Instance.ReleaseEditor(this);
        }

        // ================= Werkzeuge =================

        internal void SelectTool(string tool)
        {
            CommitText();
            Deselect();
            if (tool == "drag" && _tool != "drag") _toolBefore = _tool;
            _tool = tool;
            foreach (var tb in ToolPanel.Children.OfType<ToggleButton>())
                tb.IsChecked = (string)tb.Tag == tool;
            Board.Cursor = tool switch { "text" => Cursors.IBeam, "move" => Cursors.SizeAll, "drag" => Cursors.Hand, _ => Cursors.Cross };
            ShowDragReady();
            UpdateStatus();
        }

        private IEnumerable<UIElement> Annotations() =>
            Board.Children.OfType<UIElement>().Where(e => e != BaseImage && e != _dim && e != _preview && e != _selFrame && !_grips.Contains(e) && !(e is FrameworkElement fe && SuggestTag.Equals(fe.Tag)));

        private State Current() => new(_base, Annotations().Select(e => (e, Canvas.GetLeft(e), Canvas.GetTop(e))).ToList(), _click);

        private void PushUndo()
        {
            _undo.Push(Current());
            _redo.Clear();
            _nudged = null;
        }

        private void Restore(State s)
        {
            Deselect();
            foreach (var el in Annotations().ToList()) Board.Children.Remove(el);
            if (s.Base != _base) { SetBase(s.Base); ClearSuggestions(); }
            _click = s.Click;
            foreach (var (el, x, y) in s.Elements)
            {
                Canvas.SetLeft(el, x); Canvas.SetTop(el, y);
                Board.Children.Add(el);
            }
            _checked = false; // eine Schwärzung kann wieder weg sein → vor dem Senden neu prüfen
        }

        private void OnUndo(object sender, RoutedEventArgs e) => Undo();
        private void OnRedo(object sender, RoutedEventArgs e) => Redo();

        internal void Redo()
        {
            CommitText();
            if (_redo.Count == 0 || _moving) return;
            _undo.Push(Current());
            Restore(_redo.Pop());
            MarkDirty();
        }

        internal void Undo()
        {
            CommitText();
            if (_undo.Count == 0 || _moving) return;
            _redo.Push(Current());
            Restore(_undo.Pop());
            if (_undo.Count > 0) MarkDirty();
            else { _unsaved = false; DirtyMark.Visibility = Visibility.Collapsed; }
        }

        private Point Clamp(Point p) => new(Math.Clamp(p.X, 0, Board.Width), Math.Clamp(p.Y, 0, Board.Height));

        private static Rect RectOf(Point a, Point b) => new(a, b);

        private void Place(FrameworkElement el, Rect r)
        {
            Canvas.SetLeft(el, r.X); Canvas.SetTop(el, r.Y);
            el.Width = r.Width; el.Height = r.Height;
        }

        private double StrokeWidth => Math.Clamp(Math.Min(_base.PixelWidth, _base.PixelHeight) / 220.0, 3, 8) * new[] { 0.5, 1, 2 }[_size];

        private static string ColorId(string setting)
        {
            try { return ((Color)ColorConverter.ConvertFromString(setting)).ToString(); }
            catch (Exception) { return ""; } // von Hand geänderte Einstellung: es bleibt bei Orange
        }

        /// <summary>Farbe für neue Markierungen und für die ausgewählte.</summary>
        private void ChangeColor(Brush color)
        {
            _color = color;
            Restyle(color, null);
            var id = color.ToString();
            if (ColorId(App.Instance.Settings.EditorColor) == id) return;
            App.Instance.Settings.EditorColor = id;
            App.Instance.Settings.Save();
        }

        /// <summary>Gilt für neue Markierungen. Eine ausgewählte ändert <see cref="Restyle"/>.</summary>
        internal void SetSize(int size)
        {
            _size = Math.Clamp(size, 0, 2);
            ((RadioButton)SizePanel.Children[_size]).IsChecked = true;
        }

        private void ChangeSize(int size)
        {
            SetSize(size);
            Restyle(null, _size);
            if (App.Instance.Settings.EditorSize == _size) return;
            App.Instance.Settings.EditorSize = _size; // auch beim nächsten Screenshot
            App.Instance.Settings.Save();
        }

        private void OnBoardDown(object sender, MouseButtonEventArgs e)
        {
            if (DragReady) { OnDragOutDown(sender, e); return; }
            var p = Clamp(e.GetPosition(Board));

            if (_tool == "text")
            {
                if (_editingText != null) { CommitText(); return; }
                StartText(p, LabelAt(p));
                e.Handled = true;
                return;
            }

            CommitText();
            if (_tool == "step") { AddStep(p); return; }
            if (_tool == "move")
            {
                if (GripAt(p) is >= 0 and var grip)
                {
                    BeginResize(grip, p);
                    Board.CaptureMouse();
                    return;
                }
                if (SelectAt(p))
                {
                    if (e.ClickCount == 2 && _selected is TextBlock label)
                    {
                        StartText(p, label);
                        e.Handled = true;
                        return;
                    }
                    _dragStart = p;
                    _moveFrom = new Point(Canvas.GetLeft(_selected), Canvas.GetTop(_selected));
                    Board.CaptureMouse();
                }
                return;
            }
            StartShape(p);
            Board.CaptureMouse();
        }

        private void StartShape(Point p)
        {
            _dragStart = p;
            _penLine = _tool == "pen" ? new PolyLineSegment(new[] { p }, true) { IsSmoothJoin = true } : null;
            _preview = _tool switch
            {
                "line" or "pen" => new Path { Stroke = _color, StrokeThickness = StrokeWidth, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round },
                "ellipse" => new Ellipse { Stroke = _color, StrokeThickness = StrokeWidth },
                "arrow" => new Path { Stroke = _color, Fill = _color, StrokeThickness = StrokeWidth, StrokeStartLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round },
                "rect" => new Rectangle { Stroke = _color, StrokeThickness = StrokeWidth },
                "marker" => new Rectangle { Fill = WithAlpha(_color, 0x55) },
                "black" => new Rectangle { Fill = Brushes.Black },
                "spot" => new Rectangle { Fill = Brushes.Transparent, Tag = SpotTag },
                _ => new Rectangle { Stroke = (Brush)FindResource("Accent"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x22, 0xF2, 0x8C, 0x28)) }
            };
            if (_penLine != null)
                ((Path)_preview).Data = new PathGeometry(new[] { new PathFigure(p, new PathSegment[] { _penLine }, false) { IsFilled = false } });
            Board.Children.Add(_preview);
            UpdatePreview(p);
        }

        private static bool ShiftHeld => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        /// <summary>Mit Umschalt: Linien in 45°-Schritten, Rechteck und Ellipse gleichmäßig. Bleibt innerhalb des Bildes.</summary>
        private Point Snap(Point p, bool shift) => _dragStart is Point a ? Snap(a, p, _tool, shift) : p;

        private Point Snap(Point a, Point p, string tool, bool shift)
        {
            if (!shift || tool == "cut") return p;
            var v = p - a;
            double sx = v.X < 0 ? -1 : 1, sy = v.Y < 0 ? -1 : 1;
            double roomX = sx < 0 ? a.X : Board.Width - a.X, roomY = sy < 0 ? a.Y : Board.Height - a.Y;
            double side = Math.Min(Math.Max(Math.Abs(v.X), Math.Abs(v.Y)), Math.Min(roomX, roomY));
            switch (tool)
            {
                case "rect" or "ellipse":
                    return new Point(a.X + sx * side, a.Y + sy * side);
                case "arrow" or "line":
                    double angle = Math.Atan2(Math.Abs(v.Y), Math.Abs(v.X)) * 180 / Math.PI;
                    if (angle < 22.5) return new Point(p.X, a.Y);
                    if (angle > 67.5) return new Point(a.X, p.Y);
                    return new Point(a.X + sx * side, a.Y + sy * side);
                default:
                    return p;
            }
        }

        private void OnBoardMove(object sender, MouseEventArgs e)
        {
            if (DragReady) { OnDragOutMove(sender, e); return; }
            var p = Clamp(e.GetPosition(Board));
            if (_dragStart == null)
            {
                if (_tool == "move") Board.Cursor = GripAt(p) >= 0 ? Cursors.Cross : Cursors.SizeAll;
                return;
            }
            if (_grip >= 0) ResizeTo(p, ShiftHeld);
            else if (_tool == "move") MoveTo(p - _dragStart.Value);
            else UpdatePreview(Snap(p, ShiftHeld));
        }

        private void UpdatePreview(Point p)
        {
            if (_penLine != null)
            {
                if ((p - _penLine.Points[^1]).Length >= 1.5) _penLine.Points.Add(p);
                Canvas.SetLeft(_preview, 0); Canvas.SetTop(_preview, 0);
            }
            else if (_preview is Path path)
            {
                SetLine(path, new LineMark(_tool == "arrow", _dragStart.Value, p));
                Canvas.SetLeft(path, 0); Canvas.SetTop(path, 0);
            }
            else Place(_preview, _tool == "cut" ? CutBand(_dragStart.Value, p) : RectOf(_dragStart.Value, p));
        }

        private void OnBoardUp(object sender, MouseButtonEventArgs e)
        {
            if (DragReady) _dragOutFrom = null;
            if (_dragStart == null) return;
            _cutSeam = !ShiftHeld;
            FinishDrag(Snap(Clamp(e.GetPosition(Board)), ShiftHeld));
        }

        private void FinishDrag(Point end)
        {
            if (_tool != "move") UpdatePreview(end);
            var start = _dragStart.Value;
            var preview = _preview;
            _dragStart = null; // vor dem Loslassen, sonst bräche CancelDrag das Ziehen ab
            _preview = null;
            Board.ReleaseMouseCapture();
            if (_tool == "move") { EndMove(); return; }
            Board.Children.Remove(preview);

            var r = RectOf(start, end);
            bool tooSmall = _tool switch
            {
                "arrow" or "line" => (end - start).Length < 6,
                "pen" => _penLine.Points.Count < 3,
                "cut" => Math.Max(r.Width, r.Height) < 4,
                _ => r.Width < 4 || r.Height < 4
            };
            if (tooSmall) return;

            var ir = new Int32Rect((int)r.X, (int)r.Y, (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height));
            switch (_tool)
            {
                case "crop":
                    CropTo(ir);
                    break;

                case "cut":
                    if (!CutOut(start, end)) return;
                    break;

                case "pixel":
                    if (!PixelateRegion(ir)) return;
                    break;

                default:
                    PushUndo();
                    AddMark(preview);
                    break;
            }
            MarkDirty();
        }

        /// <summary>Für den Selbsttest: Ist das ganze Bild ohne Scrollen zu sehen?</summary>
        internal bool FitsView => Scroller.ScrollableWidth < 1 && Scroller.ScrollableHeight < 1;
        internal double ShownWidth => Zoomer.DesiredSize.Width - 48;
        internal void SetZoom(double zoom) { _zoom = zoom; ApplyZoom(); }
        internal string ViewInfo => FormattableString.Invariant($"dpi {_dpi} / {VisualTreeHelper.GetDpi(this).DpiScaleX}, Zoom {_zoom:0.##}, Fenster {ActualWidth:0}×{ActualHeight:0}, Ansicht {Scroller.ActualWidth:0}×{Scroller.ActualHeight:0}, Bild {_base.PixelWidth}×{_base.PixelHeight}");

        /// <summary>Für den Selbsttest: zeichnet wie mit der Maus, vom ersten bis zum letzten Punkt.</summary>
        internal void Draw(string tool, bool shift, params Point[] points)
        {
            SelectTool(tool);
            StartShape(points[0]);
            foreach (var p in points.Skip(1)) UpdatePreview(Snap(p, shift));
            _cutSeam = !shift;
            FinishDrag(Snap(points[^1], shift));
        }

        /// <summary>Bricht ein angefangenes Ziehen ab. Eine schon verschobene Markierung bleibt, wo sie ist.</summary>
        internal void CancelDrag()
        {
            if (_dragStart == null) return;
            _dragStart = null;
            if (_preview != null) Board.Children.Remove(_preview);
            _preview = null;
            EndMove();
        }

        internal void CropTo(Int32Rect ir)
        {
            ir = Img.Clamp(_base, ir);
            ReplaceBase(Img.Crop(Flatten(), ir), p => new Point(p.X - ir.X, p.Y - ir.Y));
        }

        /// <summary>Neues Grundbild, in dem alle Markierungen schon enthalten sind.</summary>
        /// <param name="moved">Wohin eine Stelle des alten Bildes kommt; null = sie ist weg.</param>
        private void ReplaceBase(BitmapSource img, Func<Point, Point?> moved)
        {
            PushUndo();
            foreach (var el in Annotations().ToList()) Board.Children.Remove(el);
            if (HasOpenFindings) _checked = false; // die Vorschläge verschwinden, die Daten im Bild nicht
            ClearSuggestions();
            SetBase(img);
            _click = _click is { } c && moved(c) is { } to && new Rect(0, 0, img.PixelWidth, img.PixelHeight).Contains(to) ? to : null;
            FitZoom();
            MarkDirty();
        }

        /// <summary>Verpixelt, was gerade zu sehen ist – nicht das Original, sonst käme Geschwärztes wieder zum Vorschein.</summary>
        internal bool PixelateRegion(Int32Rect ir)
        {
            ir = Img.Clamp(_base, ir);
            var px = Img.Pixelate(Flatten(), ir, Math.Max(8, (int)(Math.Min(_base.PixelWidth, _base.PixelHeight) / 80.0)));
            if (px == null) return false;
            PushUndo();
            var img = new Image { Source = px, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            Place(img, new Rect(ir.X, ir.Y, ir.Width, ir.Height));
            Board.Children.Add(img);
            MarkDirty();
            return true;
        }

        private static Brush WithAlpha(Brush b, byte a)
        {
            var c = ((SolidColorBrush)b).Color;
            return new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
        }

        private static void SetLine(Path path, LineMark line)
        {
            path.Tag = line;
            path.Data = line.Arrow ? ArrowGeometry(line.A, line.B, path.StrokeThickness) : new LineGeometry(line.A, line.B);
        }

        private static Geometry ArrowGeometry(Point a, Point b, double th)
        {
            var v = b - a;
            if (v.Length < 1) return Geometry.Empty;
            v.Normalize();
            var n = new Vector(-v.Y, v.X);
            double head = Math.Max(14, th * 4.5), half = head * 0.55;
            var basePt = b - v * head * 0.85;

            var g = new PathGeometry();
            g.Figures.Add(new PathFigure(a, new[] { new LineSegment(basePt, true) }, false) { IsFilled = false });
            g.Figures.Add(new PathFigure(b, new PathSegment[]
            {
                new LineSegment(b - v * head + n * half, true),
                new LineSegment(b - v * head - n * half, true)
            }, true));
            return g;
        }

        internal double AddArrow(Point a, Point b)
        {
            PushUndo();
            var path = new Path { Stroke = _color, Fill = _color, StrokeThickness = StrokeWidth };
            SetLine(path, new LineMark(true, a, b));
            Canvas.SetLeft(path, 0); Canvas.SetTop(path, 0);
            Board.Children.Add(path);
            MarkDirty();
            return path.StrokeThickness;
        }

        // ---- Schrittnummern ----

        /// <summary>Nummerierter Kreis; die nächste Nummer folgt auf die höchste vorhandene.</summary>
        private sealed class StepMark : Border
        {
            public int Number { get; init; }
            public double FontBase { get; init; }
        }

        internal int AddStep(Point p)
        {
            int number = NextStep;
            var mark = MakeStep(number, _color, FontSizeForImage, p);
            PushUndo();
            Board.Children.Add(mark);
            MarkDirty();
            return number;
        }

        private int NextStep => Annotations().OfType<StepMark>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;

        private StepMark MakeStep(int number, Brush color, double fontSize, Point center)
        {
            double d = Math.Round(fontSize * 1.7);
            var c = ((SolidColorBrush)color).Color;
            var ink = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140 ? Brushes.Black : Brushes.White; // lesbar auf jeder Farbe
            var mark = new StepMark
            {
                Number = number,
                FontBase = fontSize,
                Background = color,
                BorderBrush = ink,
                BorderThickness = new Thickness(Math.Max(1.5, d / 20)),
                CornerRadius = new CornerRadius(d / 2),
                Child = new TextBlock
                {
                    Text = number.ToString(),
                    Foreground = ink,
                    FontFamily = (FontFamily)FindResource("Mono"),
                    FontWeight = FontWeights.Bold,
                    FontSize = fontSize * (number > 99 ? 0.65 : 0.95),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Place(mark, new Rect(center.X - d / 2, center.Y - d / 2, d, d));
            return mark;
        }

        // ---- Auswählen, verschieben, löschen ----

        private static Rect BoundsOf(FrameworkElement el)
        {
            double x = Canvas.GetLeft(el), y = Canvas.GetTop(el);
            if (el is Path path)
            {
                var b = path.Data.GetRenderBounds(new Pen(Brushes.Black, path.StrokeThickness));
                b.Offset(x, y);
                return b;
            }
            return new Rect(x, y, double.IsNaN(el.Width) ? el.ActualWidth : el.Width, double.IsNaN(el.Height) ? el.ActualHeight : el.Height);
        }

        /// <summary>Trifft der Klick die Markierung selbst? Bei Rahmen und Pfeilen zählt die Linie samt etwas Spielraum.</summary>
        private static bool HitsShape(FrameworkElement el, Point p)
        {
            var b = BoundsOf(el);
            const double slack = 6;
            if (el is Path path)
            {
                var local = new Point(p.X - Canvas.GetLeft(el), p.Y - Canvas.GetTop(el));
                return path.Data.FillContains(local) || path.Data.StrokeContains(new Pen(Brushes.Black, path.StrokeThickness + 2 * slack), local);
            }
            if (el is Ellipse ring)
            {
                double t = ring.StrokeThickness;
                var line = new EllipseGeometry(new Point(b.X + b.Width / 2, b.Y + b.Height / 2), Math.Max(0, (b.Width - t) / 2), Math.Max(0, (b.Height - t) / 2));
                return line.StrokeContains(new Pen(Brushes.Black, t + 2 * slack), p);
            }
            if (el is Rectangle { Fill: null } frame)
            {
                var outer = Rect.Inflate(b, slack, slack);
                double inset = frame.StrokeThickness + slack;
                bool inside = b.Width > 2 * inset && b.Height > 2 * inset && Rect.Inflate(b, -inset, -inset).Contains(p);
                return outer.Contains(p) && !inside;
            }
            return b.Contains(p);
        }

        /// <summary>Wählt die oberste Markierung an dieser Stelle. Verpixelte Stellen bleiben fest: Sie verdecken genau das, was darunter liegt.</summary>
        internal bool SelectAt(Point p)
        {
            Deselect();
            Board.UpdateLayout();
            var all = Annotations().OfType<FrameworkElement>().Reverse().ToList();
            var hit = all.FirstOrDefault(el => HitsShape(el, p)) ?? all.FirstOrDefault(el => BoundsOf(el).Contains(p));
            if (hit == null) return false;
            if (hit is Image)
            {
                StatusText.Text = Lang.T("Verpixeltes bleibt fest", "Pixelated areas stay put");
                StatusText.ToolTip = Lang.T("Verpixelte Stellen lassen sich nicht verschieben, nur rückgängig machen.", "Pixelated areas cannot be moved, only undone.");
                return false;
            }
            Select(hit);
            return true;
        }

        private void Select(FrameworkElement hit)
        {
            _selected = hit;
            _selFrame = new Rectangle
            {
                Stroke = (Brush)FindResource("Accent"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
                IsHitTestVisible = false
            };
            Board.Children.Add(_selFrame);
            foreach (var _ in GripPoints(hit))
            {
                var g = new Rectangle { Fill = (Brush)FindResource("Text"), Stroke = (Brush)FindResource("Accent"), IsHitTestVisible = false };
                _grips.Add(g);
                Board.Children.Add(g);
            }
            PlaceFrame();
            ShowSelectionHint();
        }

        private void ShowSelectionHint()
        {
            StatusText.Text = _selected is TextBlock ? Lang.T("Doppelklick = Text ändern", "Double-click = edit text")
                : _grips.Count > 0 ? Lang.T("Griffe ziehen = Größe", "Drag handles = size")
                : Lang.T("ausgewählt", "selected");
            StatusText.ToolTip = Lang.T("Pfeiltasten = verschieben, Strg+D = verdoppeln, Entf = löschen. Farbe und Strichstärke rechts oben gelten auch für die Auswahl.",
                "Arrow keys = move, Ctrl+D = duplicate, Del = delete. Color and thickness at the top right also apply to the selection.");
        }

        /// <summary>So viele Bildpixel entsprechen einer Einheit auf dem Bildschirm.</summary>
        private double ImagePerUnit => _dpi / _zoom;

        private void PlaceFrame()
        {
            Place(_selFrame, Rect.Inflate(BoundsOf(_selected), 4, 4));
            var points = GripPoints(_selected);
            double size = 9 * ImagePerUnit;
            for (int i = 0; i < _grips.Count; i++)
            {
                _grips[i].StrokeThickness = 1.5 * ImagePerUnit;
                Place(_grips[i], new Rect(points[i].X - size / 2, points[i].Y - size / 2, size, size));
            }
        }

        // ---- Nachträglich ändern ----
        // Geändert wird immer eine Kopie, die das Original ersetzt. So findet „Rückgängig“ das Original unverändert wieder.

        /// <summary>Griffe: beide Enden einer Linie oder die vier Ecken, reihum. Leer = feste Größe.</summary>
        private static List<Point> GripPoints(FrameworkElement el)
        {
            var at = new Vector(Canvas.GetLeft(el), Canvas.GetTop(el));
            if (el.Tag is LineMark line) return new() { line.A + at, line.B + at };
            if (el is not (Rectangle or Ellipse)) return new();
            var b = BoundsOf(el);
            return new() { b.TopLeft, b.TopRight, b.BottomRight, b.BottomLeft };
        }

        private int GripAt(Point p)
        {
            if (_selected == null) return -1;
            double reach = 9 * ImagePerUnit;
            var points = GripPoints(_selected);
            int best = -1;
            for (int i = 0; i < points.Count; i++)
                if ((points[i] - p).Length <= reach && (best < 0 || (points[i] - p).Length < (points[best] - p).Length)) best = i;
            return best;
        }

        private void BeginResize(int grip, Point p)
        {
            var points = GripPoints(_selected);
            _grip = grip;
            _anchor = points[(grip + points.Count / 2) % points.Count];
            _dragStart = p;
        }

        private void ResizeTo(Point p, bool shift)
        {
            if (_selected == null) return;
            bool isLine = _selected.Tag is LineMark;
            p = Snap(_anchor, p, isLine ? "line" : "rect", shift);
            var r = RectOf(_anchor, p);
            if (isLine ? (p - _anchor).Length < 6 : r.Width < 4 || r.Height < 4) return;
            if (!_moving)
            {
                if ((p - _dragStart.Value).Length < 2) return; // reines Anklicken ändert nichts
                PushUndo();
                Swap(Copy(_selected, null, null));
                _moving = true;
            }
            if (_selected.Tag is LineMark line)
            {
                var local = p - new Vector(Canvas.GetLeft(_selected), Canvas.GetTop(_selected));
                SetLine((Path)_selected, _grip == 0 ? line with { A = local } : line with { B = local });
            }
            else Place(_selected, r);
            PlaceFrame();
        }

        /// <summary>Ersetzt die Auswahl auf derselben Ebene und lässt sie ausgewählt.</summary>
        private void Swap(FrameworkElement by)
        {
            int layer = Board.Children.IndexOf(_selected);
            Board.Children.RemoveAt(layer);
            Board.Children.Insert(layer, by);
            _selected = by;
        }

        /// <summary>Schwarze Balken sind Schwärzungen und behalten ihre Farbe.</summary>
        private static bool IsRedaction(FrameworkElement el) => el is Rectangle { Stroke: null, Fill: SolidColorBrush { Color.A: 255 } };

        /// <summary>Kopie einer Markierung, wahlweise in anderer Farbe (<paramref name="color"/>) oder in der aktuellen Strichstärke.</summary>
        private FrameworkElement Copy(FrameworkElement el, Brush color, int? size)
        {
            double stroke(double old) => size == null ? old : StrokeWidth;
            FrameworkElement copy;
            switch (el)
            {
                case StepMark s:
                    return MakeStep(s.Number, color ?? s.Background, size == null ? s.FontBase : FontSizeForImage,
                        new Point(Canvas.GetLeft(s) + s.Width / 2, Canvas.GetTop(s) + s.Height / 2));
                case TextBlock t:
                    copy = new TextBlock { Text = t.Text, Foreground = color ?? t.Foreground, FontFamily = t.FontFamily, FontSize = size == null ? t.FontSize : FontSizeForImage, Effect = t.Effect };
                    break;
                case Path p:
                    var path = new Path
                    {
                        Stroke = color ?? p.Stroke, Fill = p.Fill == null ? null : color ?? p.Fill, StrokeThickness = stroke(p.StrokeThickness), Data = p.Data,
                        StrokeStartLineCap = p.StrokeStartLineCap, StrokeEndLineCap = p.StrokeEndLineCap, StrokeLineJoin = p.StrokeLineJoin
                    };
                    if (p.Tag is LineMark line) SetLine(path, line); // die Pfeilspitze wächst mit der Strichstärke
                    copy = path;
                    break;
                case Shape s:
                    Shape shape = s is Ellipse ? new Ellipse() : new Rectangle();
                    shape.Stroke = s.Stroke == null ? null : color ?? s.Stroke;
                    shape.StrokeThickness = s.Stroke == null ? s.StrokeThickness : stroke(s.StrokeThickness);
                    shape.Fill = s.Fill == null || color == null || IsRedaction(s) ? s.Fill : WithAlpha(color, 0x55);
                    shape.Width = s.Width; shape.Height = s.Height;
                    shape.Tag = s.Tag; // eine hervorgehobene Stelle bleibt eine
                    copy = shape;
                    break;
                default:
                    throw new InvalidOperationException(el.GetType().Name);
            }
            Canvas.SetLeft(copy, Canvas.GetLeft(el)); Canvas.SetTop(copy, Canvas.GetTop(el));
            return copy;
        }

        /// <summary>Gibt der ausgewählten Markierung eine andere Farbe oder die aktuelle Strichstärke.</summary>
        internal void Restyle(Brush color, int? size)
        {
            if (_selected == null || _moving) return;
            bool filled = _selected is Rectangle { Stroke: null };
            if (color != null ? IsRedaction(_selected) || IsSpot(_selected) : filled) return; // Schwärzung bleibt schwarz, Flächen haben keinen Strich
            var copy = Copy(_selected, color, size);
            PushUndo();
            Swap(copy);
            Board.UpdateLayout();
            PlaceFrame();
            _checked = false; // kleinere Schrift kann etwas freigeben → vor dem Senden neu prüfen
            MarkDirty();
        }

        /// <summary>Verdoppelt die Auswahl etwas versetzt; eine Schrittnummer bekommt die nächste Zahl.</summary>
        internal void Duplicate()
        {
            if (_selected == null || _moving) return;
            var el = _selected;
            var copy = el is StepMark s ? MakeStep(NextStep, s.Background, s.FontBase, new Point(Canvas.GetLeft(s) + s.Width / 2, Canvas.GetTop(s) + s.Height / 2)) : Copy(el, null, null);
            // Nach rechts unten, am Bildrand in die andere Richtung
            var b = BoundsOf(el);
            const double step = 16;
            Canvas.SetLeft(copy, Canvas.GetLeft(copy) + (b.Right + step > Board.Width ? -step : step));
            Canvas.SetTop(copy, Canvas.GetTop(copy) + (b.Bottom + step > Board.Height ? -step : step));
            PushUndo();
            Deselect();
            AddMark(copy);
            Board.UpdateLayout();
            Select(copy);
            MarkDirty();
        }

        /// <summary>Für den Selbsttest: zieht wie mit der Maus an einem Griff der Auswahl.</summary>
        internal bool DragGrip(Point from, Point to, bool shift = false)
        {
            int grip = GripAt(from);
            if (grip < 0) return false;
            BeginResize(grip, from);
            ResizeTo(to, shift);
            _dragStart = null;
            EndMove();
            return true;
        }

        private void Deselect()
        {
            if (_selected == null) return;
            Board.Children.Remove(_selFrame);
            foreach (var g in _grips) Board.Children.Remove(g);
            _grips.Clear();
            _selected = null; _selFrame = null; _nudged = null;
            UpdateStatus();
        }

        private void MoveTo(Vector delta)
        {
            if (_selected == null) return;
            if (!_moving)
            {
                if (delta.Length < 2) return; // reines Anklicken verschiebt nichts
                PushUndo();
                _moving = true;
            }
            Canvas.SetLeft(_selected, _moveFrom.X + delta.X);
            Canvas.SetTop(_selected, _moveFrom.Y + delta.Y);
            PlaceFrame();
        }

        private void EndMove()
        {
            _grip = -1;
            if (!_moving) return;
            _moving = false;
            _checked = false; // unter einem verschobenen Balken kann etwas zum Vorschein kommen → vor dem Senden neu prüfen
            MarkDirty();
        }

        internal void MoveSelected(Vector delta)
        {
            _moveFrom = new Point(Canvas.GetLeft(_selected), Canvas.GetTop(_selected));
            MoveTo(delta);
            EndMove();
        }

        /// <summary>Verschiebt die Auswahl mit den Pfeiltasten. Mehrere Schritte hintereinander zählen als eine Änderung.</summary>
        internal void Nudge(double dx, double dy)
        {
            if (_selected == null || _moving) return;
            if (_nudged != _selected) { PushUndo(); _nudged = _selected; }
            Canvas.SetLeft(_selected, Canvas.GetLeft(_selected) + dx);
            Canvas.SetTop(_selected, Canvas.GetTop(_selected) + dy);
            PlaceFrame();
            _checked = false;
            MarkDirty();
        }

        internal void DeleteSelected()
        {
            if (_selected == null || _moving) return;
            PushUndo();
            var el = _selected;
            Deselect();
            Board.Children.Remove(el);
            _checked = false;
            MarkDirty();
        }

        // ---- Text ----

        private double FontSizeForImage => Math.Clamp(Math.Min(_base.PixelWidth, _base.PixelHeight) / 28.0, 16, 48) * new[] { 0.7, 1, 1.5 }[_size];

        private TextBlock LabelAt(Point p)
        {
            Board.UpdateLayout();
            return Annotations().OfType<TextBlock>().LastOrDefault(l => BoundsOf(l).Contains(p));
        }

        /// <summary>Für den Selbsttest: schreibt Text oder ändert den vorhandenen an dieser Stelle.</summary>
        internal void TypeText(Point p, string text)
        {
            CommitText();
            StartText(p, LabelAt(p));
            _editingText.Text = text;
            CommitText();
        }

        /// <summary>Öffnet das Eingabefeld, für neuen Text oder um <paramref name="existing"/> zu ändern.</summary>
        private void StartText(Point p, TextBlock existing = null)
        {
            Deselect();
            _editingLabel = existing;
            if (existing != null) existing.Visibility = Visibility.Hidden;
            var ink = existing?.Foreground ?? _color;
            double size = existing?.FontSize ?? FontSizeForImage;
            var tb = new TextBox
            {
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x1E, 0x1F, 0x1C)),
                Text = existing?.Text ?? "",
                Foreground = ink,
                CaretBrush = ink,
                BorderBrush = (Brush)FindResource("Accent"),
                FontFamily = (FontFamily)FindResource("Mono"),
                FontSize = size,
                MinWidth = 60,
                AcceptsReturn = true,
                Padding = new Thickness(4, 2, 4, 2)
            };
            // Beim Übernehmen rückt der Text um (5, 3) ein; beim Ändern umgekehrt, damit er nicht wandert
            Canvas.SetLeft(tb, existing == null ? p.X : Canvas.GetLeft(existing) - 5);
            Canvas.SetTop(tb, existing == null ? p.Y - size * 0.7 : Canvas.GetTop(existing) - 3);
            tb.CaretIndex = tb.Text.Length;
            tb.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    _editingText = null;
                    if (_editingLabel != null) _editingLabel.Visibility = Visibility.Visible;
                    _editingLabel = null;
                    Board.Children.Remove(tb);
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift) { CommitText(); e.Handled = true; }
            };
            tb.LostKeyboardFocus += (_, _) => { if (_editingText == tb) CommitText(); };
            Board.Children.Add(tb);
            _editingText = tb;
            Dispatcher.BeginInvoke(() => { tb.Focus(); Keyboard.Focus(tb); }, System.Windows.Threading.DispatcherPriority.Input);
        }

        private void CommitText()
        {
            var tb = _editingText;
            if (tb == null) return;
            _editingText = null;
            Board.Children.Remove(tb);
            var old = _editingLabel;
            _editingLabel = null;
            if (old != null) old.Visibility = Visibility.Visible;
            bool empty = string.IsNullOrWhiteSpace(tb.Text);
            if (old == null ? empty : tb.Text == old.Text) return;

            PushUndo();
            int layer = Board.Children.Count;
            if (old != null)
            {
                layer = Board.Children.IndexOf(old);
                Board.Children.Remove(old);
                _checked = false; // unter dem alten Text kann etwas zum Vorschein kommen → vor dem Senden neu prüfen
                if (empty) { MarkDirty(); return; }
            }
            var label = new TextBlock
            {
                Text = tb.Text,
                Foreground = tb.Foreground,
                FontFamily = tb.FontFamily,
                FontSize = tb.FontSize,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1, Opacity = 0.9 }
            };
            Canvas.SetLeft(label, Canvas.GetLeft(tb) + 5);
            Canvas.SetTop(label, Canvas.GetTop(tb) + 3);
            Board.Children.Insert(layer, label);
            MarkDirty();
        }

        // ================= Rendern =================

        /// <summary>Bild mit allen Markierungen als ein Bitmap (in Originalpixeln).</summary>
        /// <param name="dim">false = ohne die Abdunklung beim Hervorheben. Für die Prüfung auf sensible Daten, damit sie nichts übersieht.</param>
        internal BitmapSource Flatten(bool commitText = true, bool dim = true)
        {
            if (commitText) CommitText();
            if (!Annotations().Any()) return _base; // unverändert → exakte Originalpixel

            UpdateDim();
            if (_dim != null && !dim) _dim.Visibility = Visibility.Hidden;
            foreach (var s in _suggestions) s.Rect.Visibility = Visibility.Hidden;
            if (_selFrame != null) _selFrame.Visibility = Visibility.Hidden;
            foreach (var g in _grips) g.Visibility = Visibility.Hidden;
            Board.UpdateLayout();
            int w = _base.PixelWidth, h = _base.PixelHeight;
            // Nur die Markierungen zeichnen und auf die Originalpixel setzen: WPF verkleinert sehr lange Bilder sonst intern.
            // In Streifen, damit auch die Markierungen in voller Auflösung bleiben.
            BaseImage.Visibility = Visibility.Hidden;
            Board.UpdateLayout();
            const int stripHeight = 2048;
            var pixels = Img.Pixels(_base.Format == PixelFormats.Bgra32 ? _base : new FormatConvertedBitmap(_base, PixelFormats.Bgra32, null, 0));
            for (int y = 0; y < h; y += stripHeight)
            {
                int sh = Math.Min(stripHeight, h - y);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    var brush = new VisualBrush(Board)
                    {
                        Viewbox = new Rect(0, y, w, sh),
                        ViewboxUnits = BrushMappingMode.Absolute,
                        Stretch = Stretch.Fill
                    };
                    dc.DrawRectangle(brush, null, new Rect(0, 0, w, sh));
                }
                var rtb = new RenderTargetBitmap(w, sh, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                var over = Img.Pixels(rtb); // Farben sind schon mit der Deckkraft multipliziert
                for (int i = 0, o = y * w * 4; i < over.Length; i += 4, o += 4)
                {
                    int rest = 255 - over[i + 3];
                    if (rest == 255) continue;
                    for (int c = 0; c < 4; c++) pixels[o + c] = (byte)Math.Min(255, over[i + c] + (pixels[o + c] * rest + 127) / 255);
                }
            }
            BaseImage.Visibility = Visibility.Visible;
            foreach (var s in _suggestions) s.Rect.Visibility = Visibility.Visible;
            if (_selFrame != null) _selFrame.Visibility = Visibility.Visible;
            foreach (var g in _grips) g.Visibility = Visibility.Visible;
            if (_dim != null) _dim.Visibility = Visibility.Visible;

            var copy = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            copy.Freeze();
            return copy;
        }

        // ================= Sensible Daten =================

        private async void OnScanSensitive(object sender, RoutedEventArgs e)
        {
            var toast = Toast.Show(Lang.T("Prüfung", "Check"), Lang.T("Suche nach sensiblen Daten …", "Looking for sensitive data …"), ToastKind.Info, 0);
            try
            {
                var hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(Flatten(dim: false)));
                if (hits.Count == 0) { toast.Update(Lang.T("Prüfung", "Check"), Lang.T("Keine sensiblen Daten gefunden.", "No sensitive data found."), ToastKind.Success); toast.CloseAfter(3); return; }
                Toast.Hide(toast);
                ShowSuggestions(hits);
            }
            catch (Exception ex) { toast.Update(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error); toast.CloseAfter(6); }
        }

        private void ShowSuggestions(List<SensitiveHit> hits)
        {
            ClearSuggestions();
            var red = (Brush)FindResource("Error");
            foreach (var hit in hits)
            {
                var r = new Rectangle
                {
                    Tag = SuggestTag,
                    Stroke = red,
                    StrokeThickness = 2,
                    StrokeDashArray = new DoubleCollection { 4, 2 },
                    Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xE5, 0x53, 0x4B)),
                    Cursor = Cursors.Hand,
                    ToolTip = $"{Lang.Kind(hit.Kind)}: {hit.Value}  ·  {Lang.T("klicken = ausschließen", "click = exclude")}"
                };
                Place(r, hit.Box);
                r.MouseLeftButtonDown += (_, ev) =>
                {
                    ev.Handled = true;
                    r.Opacity = r.Opacity < 1 ? 1 : 0.3;
                    UpdateBanner();
                };
                Board.Children.Add(r);
                _suggestions.Add((hit, r));
            }
            UpdateBanner();
        }

        private IEnumerable<(SensitiveHit Hit, Rectangle Rect)> Accepted => _suggestions.Where(s => s.Rect.Opacity >= 1);

        private void UpdateBanner()
        {
            if (_suggestions.Count == 0) { Banner.Visibility = Visibility.Collapsed; return; }
            var kinds = string.Join(", ", _suggestions.Select(s => Lang.Kind(s.Hit.Kind)).Distinct());
            int n = Accepted.Count();
            BannerTitle.Text = Lang.T($"// {_suggestions.Count} sensible Stelle{(_suggestions.Count == 1 ? "" : "n")}: {kinds} ({n} markiert)",
                $"// {_suggestions.Count} sensitive item{(_suggestions.Count == 1 ? "" : "s")}: {kinds} ({n} selected)");
            bool review = _reviewTemplate != null;
            BtnRedactSend.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
            BtnRedact.Style = review ? (Style)FindResource(typeof(Button)) : (Style)FindResource("AccentButton");
            Banner.Visibility = Visibility.Visible;
        }

        private void ClearSuggestions()
        {
            foreach (var s in _suggestions) Board.Children.Remove(s.Rect);
            _suggestions.Clear();
            if (Banner != null) Banner.Visibility = Visibility.Collapsed;
        }

        internal bool NeedsCheck => !_checked;

        /// <summary>Gefundene Stellen warten noch auf „schwärzen“ oder „ignorieren“.</summary>
        internal bool HasOpenFindings => _suggestions.Count > 0;

        /// <summary>Für den Selbsttest: ein schwarzer Balken wie mit dem Werkzeug „schwärzen“.</summary>
        internal void AddRedaction(Rect r)
        {
            PushUndo();
            var black = new Rectangle { Fill = Brushes.Black };
            Place(black, r);
            Board.Children.Add(black);
            MarkDirty();
        }

        internal void Redact()
        {
            var accepted = Accepted.ToList();
            if (accepted.Count > 0)
            {
                PushUndo();
                foreach (var s in accepted)
                {
                    var black = new Rectangle { Fill = Brushes.Black };
                    Place(black, s.Hit.Box);
                    Board.Children.Add(black);
                }
                MarkDirty();
            }
            ClearSuggestions();
        }

        private void OnRedact(object sender, RoutedEventArgs e) => Redact();

        private async void OnRedactAndSend(object sender, RoutedEventArgs e)
        {
            Redact();
            await Send(_reviewTemplate ?? -1);
        }

        private void OnIgnoreSensitive(object sender, RoutedEventArgs e) => ClearSuggestions();

        // ================= Ausgabe =================

        private void OnCopy(object sender, RoutedEventArgs e) => Copy();

        private void Copy()
        {
            var flat = Flatten();
            Remember(flat);
            PrivateClipboard.SetImage(flat, false);
            _unsaved = false;
            Toast.Show(Lang.T("Kopiert", "Copied"), Lang.T("Screenshot liegt in der Zwischenablage.", "The screenshot is in the clipboard."), ToastKind.Success, 2.5);
        }

        private void OnPin(object sender, RoutedEventArgs e)
        {
            var flat = Flatten();
            Remember(flat);
            new PinWindow(flat).Show();
        }

        private void OnSave(object sender, RoutedEventArgs e) => Save(null);

        private void OnSaveAs(object sender, RoutedEventArgs e)
        {
            var s = App.Instance.Settings;
            Directory.CreateDirectory(s.SaveFolder);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                InitialDirectory = s.SaveFolder,
                FileName = FileNames.For(s, _created),
                DefaultExt = s.Format,
                Filter = Lang.T("PNG-Bild|*.png|JPG-Bild|*.jpg|WebP-Bild|*.webp|PDF-Dokument|*.pdf", "PNG image|*.png|JPG image|*.jpg|WebP image|*.webp|PDF document|*.pdf"),
                FilterIndex = Array.IndexOf(ImageFiles.Formats, ImageFiles.Clean(s.Format)) + 1
            };
            if (dlg.ShowDialog(this) == true) Save(dlg.FileName);
        }

        private string _savedPath; // automatisch vergebener Name; nochmal speichern aktualisiert dieselbe Datei

        /// <summary>Hängt _2, _3 … an, wenn die Datei schon von einem anderen Screenshot stammt.</summary>
        internal static string FreePath(string path, string own)
        {
            if (own != null && System.IO.Path.GetDirectoryName(own) == System.IO.Path.GetDirectoryName(path)
                && System.IO.Path.GetExtension(own) == System.IO.Path.GetExtension(path)) return own;
            var free = path;
            for (int i = 2; File.Exists(free); i++)
                free = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), $"{System.IO.Path.GetFileNameWithoutExtension(path)}_{i}{System.IO.Path.GetExtension(path)}");
            return free;
        }

        private void Save(string path)
        {
            var s = App.Instance.Settings;
            if (path == null)
            {
                Directory.CreateDirectory(s.SaveFolder);
                path = _savedPath = FreePath(System.IO.Path.Combine(s.SaveFolder, FileNames.For(s, _created)), _savedPath);
            }
            var fmt = ImageFiles.FromPath(path);
            var flat = Flatten();
            Remember(flat);
            File.WriteAllBytes(path, Img.Encode(flat, fmt, s.JpegQuality));
            _unsaved = false;
            DirtyMark.Visibility = Visibility.Collapsed;
            Toast.Show(Lang.T("Gespeichert", "Saved"), path, ToastKind.Success, 4);
        }

        private async void OnOcr(object sender, RoutedEventArgs e) => await App.Instance.CopyTextFrom(Flatten());

        private async void OnSendClaude(object sender, RoutedEventArgs e) =>
            await Send(_reviewTemplate ?? App.Instance.Settings.DefaultTemplateIndex);

        private void OnClaudeMenu(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = BtnClaudeMenu, Placement = PlacementMode.Top };
            var none = new MenuItem { Header = Lang.T("ohne Begleittext", "without a prompt") };
            none.Click += async (_, _) => await Send(-1);
            menu.Items.Add(none);
            var templates = App.Instance.Settings.Templates;
            for (int i = 0; i < templates.Count; i++)
            {
                int idx = i;
                var item = new MenuItem { Header = templates[i].Name, InputGestureText = templates[i].Hotkey.IsEmpty ? "" : templates[i].Hotkey.ToString() };
                item.Click += async (_, _) => await Send(idx);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private async Task Send(int templateIndex)
        {
            if (_apply != null) { Apply(); return; } // Strg+Eingabe
            if (HasOpenFindings)
            {
                Toast.Show(Lang.T("Noch nicht gesendet", "Not sent yet"), Lang.T("Entscheide zuerst in der Leiste, ob die markierten Stellen geschwärzt werden.", "First decide in the bar whether the marked items should be redacted."), ToastKind.Error, 6);
                return;
            }
            var templates = App.Instance.Settings.Templates;
            var prompt = templateIndex >= 0 && templateIndex < templates.Count ? templates[templateIndex].Text : null;
            var img = Flatten();
            Remember(img);
            IsEnabled = false;
            try
            {
                if (!await CheckBeforeSend(Flatten(dim: false), templateIndex)) return;
                if (await App.Instance.SendToClaude(img, prompt) == SendResult.Pasted)
                {
                    _unsaved = false;
                    Close();
                }
            }
            finally { IsEnabled = true; }
        }

        /// <summary>Prüft einmal vor dem Senden. Bei Funden erscheint die Leiste zum Schwärzen, gesendet wird dann noch nicht.</summary>
        internal async Task<bool> CheckBeforeSend(BitmapSource img, int templateIndex)
        {
            if (_checked || !App.Instance.Settings.CheckSensitiveBeforeSend) return true;
            List<SensitiveHit> hits;
            try { hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(img)); }
            catch (Exception ex)
            {
                if (App.Instance.SuppressPrompts) return false;
                return MessageBox.Show(this, Lang.T($"Die Prüfung auf sensible Daten hat nicht funktioniert:\n{ex.Message}\n\nTrotzdem ungeprüft senden?", $"The check for sensitive data did not work:\n{ex.Message}\n\nSend it unchecked anyway?"),
                    "Glut", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            }
            _checked = true;
            if (hits.Count == 0) return true;
            _reviewTemplate = templateIndex;
            ShowSuggestions(hits);
            return false;
        }

        // ================= Tastatur =================

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (_editingText != null) return; // Texteingabe hat Vorrang
            if (_dragStart != null)
            {
                // Mitten im Ziehen kein Werkzeugwechsel und kein Rückgängig; Esc bricht nur das Ziehen ab
                if (e.Key == Key.Escape) Board.ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            switch (e.Key)
            {
                case Key.Z when Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift): Redo(); break;
                case Key.Y when ctrl: Redo(); break;
                case Key.Z when ctrl: Undo(); break;
                case Key.Delete when _selected != null: DeleteSelected(); break;
                case Key.Escape when _selected != null && !_moving: Deselect(); break;
                case Key.D when ctrl: Duplicate(); break;
                case Key.C when ctrl: Copy(); break;
                case Key.S when ctrl: Save(null); break;
                case Key.Enter when ctrl: OnSendClaude(this, null); break;
                case Key.D0 when ctrl: _zoom = 1; ApplyZoom(); break;
                case Key.Left or Key.Right or Key.Up or Key.Down when _selected != null && !ctrl && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt):
                    int step = ShiftHeld ? 10 : 1;
                    Nudge(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
                    break;
                case Key.E when Keyboard.Modifiers == ModifierKeys.None: SelectTool("ellipse"); break;
                case Key.L when Keyboard.Modifiers == ModifierKeys.None: SelectTool("line"); break;
                case Key.F when Keyboard.Modifiers == ModifierKeys.None: SelectTool("pen"); break;
                case Key.H when Keyboard.Modifiers == ModifierKeys.None: SelectTool("spot"); break;
                case Key.X when Keyboard.Modifiers == ModifierKeys.None: SelectTool("cut"); break;
                case Key.Escape when DragReady: SelectTool(_toolBefore); break;
                case Key.Escape: Close(); break;
                case Key.D1: SelectTool("arrow"); break;
                case Key.D2: SelectTool("rect"); break;
                case Key.D3: SelectTool("text"); break;
                case Key.D4: SelectTool("marker"); break;
                case Key.D5: SelectTool("pixel"); break;
                case Key.D6: SelectTool("black"); break;
                case Key.D7: SelectTool("crop"); break;
                case Key.D8: SelectTool("step"); break;
                case Key.D9: SelectTool("move"); break;
                case Key.OemPlus or Key.Add when !ctrl: ChangeSize(_size + 1); break;
                case Key.OemMinus or Key.Subtract when !ctrl: ChangeSize(_size - 1); break;
                case Key.P when Keyboard.Modifiers == ModifierKeys.None: OnPin(this, null); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
