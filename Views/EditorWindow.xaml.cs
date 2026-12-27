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
        private readonly Stack<(BitmapSource Base, List<UIElement> Elements)> _undo = new();

        private Point? _dragStart;
        private FrameworkElement _preview;
        private TextBox _editingText;

        private readonly List<(SensitiveHit Hit, Rectangle Rect)> _suggestions = new();
        private int? _reviewTemplate;   // gesetzt = das Bild wartet auf die Prüfung vor dem Senden
        private bool _checked;          // Prüfung auf sensible Daten ist für dieses Bild gelaufen
        private bool _unsaved;          // Markierungen, die noch nirgends gesichert sind

        private double _dpi = 1;  // physische Pixel pro WPF-Einheit
        private double _zoom = 1; // 1 = 100 % (1 Bildpixel = 1 Bildschirmpixel)
        private readonly DateTime _created = DateTime.Now;

        private static Dictionary<string, string> ToolNames => new()
        {
            ["arrow"] = Lang.T("pfeil", "arrow"), ["rect"] = Lang.T("rechteck", "rectangle"), ["text"] = "text", ["marker"] = Lang.T("marker", "highlight"),
            ["pixel"] = Lang.T("verpixeln", "pixelate"), ["black"] = Lang.T("schwärzen", "redact"), ["crop"] = Lang.T("zuschneiden", "crop")
        };

        public EditorWindow(BitmapSource image, List<SensitiveHit> sensitive = null, int? reviewTemplateIndex = null)
        {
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
            App.Instance?.SetLatest(image, this);

            foreach (var tb in ToolPanel.Children.OfType<ToggleButton>())
                tb.Click += (s, _) => SelectTool((string)((ToggleButton)s).Tag);
            foreach (var sw in ((Panel)ColOrange.Parent).Children.OfType<RadioButton>())
                sw.Checked += (s, _) => _color = ((RadioButton)s).Background;
            SelectTool("arrow");

            Board.MouseLeftButtonDown += OnBoardDown;
            Board.MouseMove += OnBoardMove;
            Board.MouseLeftButtonUp += OnBoardUp;
            PreviewKeyDown += OnKey;
            Scroller.PreviewMouseWheel += OnWheel;

            SourceInitialized += (_, _) =>
            {
                Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
                _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                SizeToImage();
            };
            Loaded += (_, _) =>
            {
                FitZoom();
                if (sensitive != null && sensitive.Count > 0) ShowSuggestions(sensitive);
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

        private void FitZoom()
        {
            double availW = Math.Max(100, Scroller.ActualWidth - 56), availH = Math.Max(100, Scroller.ActualHeight - 56);
            double fit = Math.Min(availW * _dpi / _base.PixelWidth, availH * _dpi / _base.PixelHeight);
            _zoom = Math.Min(1, fit);
            ApplyZoom();
        }

        private void ApplyZoom()
        {
            Zoom.ScaleX = Zoom.ScaleY = _zoom / _dpi;
            UpdateStatus();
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

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            CommitText();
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

        private void SelectTool(string tool)
        {
            CommitText();
            _tool = tool;
            foreach (var tb in ToolPanel.Children.OfType<ToggleButton>())
                tb.IsChecked = (string)tb.Tag == tool;
            Board.Cursor = tool == "text" ? Cursors.IBeam : Cursors.Cross;
            UpdateStatus();
        }

        private IEnumerable<UIElement> Annotations() =>
            Board.Children.OfType<UIElement>().Where(e => e != BaseImage && e != _preview && !(e is FrameworkElement fe && SuggestTag.Equals(fe.Tag)));

        private void PushUndo() => _undo.Push((_base, Annotations().ToList()));

        private void OnUndo(object sender, RoutedEventArgs e) => Undo();

        private void Undo()
        {
            CommitText();
            if (_undo.Count == 0) return;
            var (b, elements) = _undo.Pop();
            foreach (var el in Annotations().ToList()) Board.Children.Remove(el);
            if (b != _base) { SetBase(b); ClearSuggestions(); }
            foreach (var el in elements) Board.Children.Add(el);
            _checked = false; // eine Schwärzung kann wieder weg sein → vor dem Senden neu prüfen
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

        private double StrokeWidth => Math.Clamp(Math.Min(_base.PixelWidth, _base.PixelHeight) / 220.0, 3, 8);

        private void OnBoardDown(object sender, MouseButtonEventArgs e)
        {
            var p = Clamp(e.GetPosition(Board));

            if (_tool == "text")
            {
                if (_editingText != null) { CommitText(); return; }
                StartText(p);
                e.Handled = true;
                return;
            }

            CommitText();
            _dragStart = p;
            _preview = _tool switch
            {
                "arrow" => new Path { Stroke = _color, Fill = _color, StrokeThickness = StrokeWidth, StrokeStartLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round },
                "rect" => new Rectangle { Stroke = _color, StrokeThickness = StrokeWidth },
                "marker" => new Rectangle { Fill = WithAlpha(_color, 0x55) },
                "black" => new Rectangle { Fill = Brushes.Black },
                _ => new Rectangle { Stroke = (Brush)FindResource("Accent"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 5, 3 }, Fill = new SolidColorBrush(Color.FromArgb(0x22, 0xF2, 0x8C, 0x28)) }
            };
            Board.Children.Add(_preview);
            UpdatePreview(p);
            Board.CaptureMouse();
        }

        private void OnBoardMove(object sender, MouseEventArgs e)
        {
            if (_dragStart == null) return;
            UpdatePreview(Clamp(e.GetPosition(Board)));
        }

        private void UpdatePreview(Point p)
        {
            if (_preview is Path path)
            {
                path.Data = ArrowGeometry(_dragStart.Value, p, StrokeWidth);
                Canvas.SetLeft(path, 0); Canvas.SetTop(path, 0);
            }
            else Place(_preview, RectOf(_dragStart.Value, p));
        }

        private void OnBoardUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragStart == null) return;
            Board.ReleaseMouseCapture();
            var start = _dragStart.Value;
            var end = Clamp(e.GetPosition(Board));
            _dragStart = null;
            var preview = _preview;
            _preview = null;
            Board.Children.Remove(preview);

            var r = RectOf(start, end);
            bool tooSmall = _tool == "arrow" ? (end - start).Length < 6 : r.Width < 4 || r.Height < 4;
            if (tooSmall) return;

            var ir = new Int32Rect((int)r.X, (int)r.Y, (int)Math.Ceiling(r.Width), (int)Math.Ceiling(r.Height));
            switch (_tool)
            {
                case "crop":
                    var flat = Flatten();
                    PushUndo();
                    foreach (var el in Annotations().ToList()) Board.Children.Remove(el);
                    ClearSuggestions();
                    SetBase(Img.Crop(flat, ir));
                    FitZoom();
                    break;

                case "pixel":
                    if (!PixelateRegion(ir)) return;
                    break;

                default:
                    PushUndo();
                    Board.Children.Add(preview);
                    break;
            }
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

        // ---- Text ----

        private double FontSizeForImage => Math.Clamp(Math.Min(_base.PixelWidth, _base.PixelHeight) / 28.0, 16, 48);

        private void StartText(Point p)
        {
            var tb = new TextBox
            {
                Background = new SolidColorBrush(Color.FromArgb(0x99, 0x1E, 0x1F, 0x1C)),
                Foreground = _color,
                CaretBrush = _color,
                BorderBrush = (Brush)FindResource("Accent"),
                FontFamily = (FontFamily)FindResource("Mono"),
                FontSize = FontSizeForImage,
                MinWidth = 60,
                AcceptsReturn = true,
                Padding = new Thickness(4, 2, 4, 2)
            };
            Canvas.SetLeft(tb, p.X); Canvas.SetTop(tb, p.Y - FontSizeForImage * 0.7);
            tb.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { Board.Children.Remove(tb); _editingText = null; e.Handled = true; }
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
            if (string.IsNullOrWhiteSpace(tb.Text)) return;

            PushUndo();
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
            Board.Children.Add(label);
            MarkDirty();
        }

        // ================= Rendern =================

        /// <summary>Bild mit allen Markierungen als ein Bitmap (in Originalpixeln).</summary>
        internal BitmapSource Flatten(bool commitText = true)
        {
            if (commitText) CommitText();
            if (!Annotations().Any()) return _base; // unverändert → exakte Originalpixel

            foreach (var s in _suggestions) s.Rect.Visibility = Visibility.Hidden;
            Board.UpdateLayout();
            int w = _base.PixelWidth, h = _base.PixelHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var brush = new VisualBrush(Board)
                {
                    Viewbox = new Rect(0, 0, w, h),
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Stretch = Stretch.Fill
                };
                dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            foreach (var s in _suggestions) s.Rect.Visibility = Visibility.Visible;

            var result = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            var copy = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, Img.Pixels(result), w * 4);
            copy.Freeze();
            return copy;
        }

        // ================= Sensible Daten =================

        private async void OnScanSensitive(object sender, RoutedEventArgs e)
        {
            var toast = Toast.Show(Lang.T("Prüfung", "Check"), Lang.T("Suche nach sensiblen Daten …", "Looking for sensitive data …"), ToastKind.Info, 0);
            try
            {
                var hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(Flatten()));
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
            App.Instance.SetLatest(flat, this);
            PrivateClipboard.SetImage(flat, false);
            _unsaved = false;
            Toast.Show(Lang.T("Kopiert", "Copied"), Lang.T("Screenshot liegt in der Zwischenablage.", "The screenshot is in the clipboard."), ToastKind.Success, 2.5);
        }

        private void OnSave(object sender, RoutedEventArgs e) => Save(null);

        private void OnSaveAs(object sender, RoutedEventArgs e)
        {
            var s = App.Instance.Settings;
            Directory.CreateDirectory(s.SaveFolder);
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                InitialDirectory = s.SaveFolder,
                FileName = DefaultFileName(s.Format),
                Filter = Lang.T("PNG-Bild|*.png|JPG-Bild|*.jpg", "PNG image|*.png|JPG image|*.jpg"),
                FilterIndex = s.Format == "jpg" ? 2 : 1
            };
            if (dlg.ShowDialog(this) == true) Save(dlg.FileName);
        }

        private string DefaultFileName(string format) => $"Glut_{_created:yyyy-MM-dd_HH-mm-ss}.{format}";

        private void Save(string path)
        {
            var s = App.Instance.Settings;
            if (path == null)
            {
                Directory.CreateDirectory(s.SaveFolder);
                path = System.IO.Path.Combine(s.SaveFolder, DefaultFileName(s.Format));
            }
            var fmt = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png";
            var flat = Flatten();
            App.Instance.SetLatest(flat, this);
            File.WriteAllBytes(path, Img.Encode(flat, fmt, s.JpegQuality));
            _unsaved = false;
            DirtyMark.Visibility = Visibility.Collapsed;
            Toast.Show(Lang.T("Gespeichert", "Saved"), path, ToastKind.Success, 4);
        }

        private async void OnOcr(object sender, RoutedEventArgs e)
        {
            var toast = Toast.Show(Lang.T("Texterkennung", "Text recognition"), Lang.T("Text wird erkannt …", "Recognizing text …"), ToastKind.Info, 0);
            try
            {
                var text = Ocr.ToText(await Ocr.RecognizeAsync(Flatten()));
                if (string.IsNullOrWhiteSpace(text)) toast.Update(Lang.T("Texterkennung", "Text recognition"), Lang.T("Kein Text gefunden.", "No text found."), ToastKind.Error);
                else
                {
                    PrivateClipboard.Retry(() => Clipboard.SetText(text));
                    toast.Update(Lang.T("Text kopiert", "Text copied"), text.Length > 140 ? text[..140] + " …" : text, ToastKind.Success);
                }
            }
            catch (Exception ex) { toast.Update(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error); }
            toast.CloseAfter(5);
        }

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
            var templates = App.Instance.Settings.Templates;
            var prompt = templateIndex >= 0 && templateIndex < templates.Count ? templates[templateIndex].Text : null;
            var img = Flatten();
            App.Instance.SetLatest(img, this);
            IsEnabled = false;
            try
            {
                if (!await CheckBeforeSend(img, templateIndex)) return;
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
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            switch (e.Key)
            {
                case Key.Z when ctrl: Undo(); break;
                case Key.C when ctrl: Copy(); break;
                case Key.S when ctrl: Save(null); break;
                case Key.Enter when ctrl: OnSendClaude(this, null); break;
                case Key.D0 when ctrl: _zoom = 1; ApplyZoom(); break;
                case Key.Escape: Close(); break;
                case Key.D1: SelectTool("arrow"); break;
                case Key.D2: SelectTool("rect"); break;
                case Key.D3: SelectTool("text"); break;
                case Key.D4: SelectTool("marker"); break;
                case Key.D5: SelectTool("pixel"); break;
                case Key.D6: SelectTool("black"); break;
                case Key.D7: SelectTool("crop"); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
