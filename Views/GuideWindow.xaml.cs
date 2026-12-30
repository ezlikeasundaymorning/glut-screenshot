using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>Ein Schritt in der Liste.</summary>
    public sealed class StepView : INotifyPropertyChanged
    {
        internal GuideStep Step { get; }
        internal Action Edited;
        private ImageSource _thumb;
        private int _number, _count;

        internal StepView(GuideStep step) => Step = step;

        public event PropertyChangedEventHandler PropertyChanged;
        private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public int Number => _number;
        public bool CanUp => _number > 1;
        public bool CanDown => _number < _count;
        public ImageSource Thumb { get => _thumb; internal set { _thumb = value; Raise(nameof(Thumb)); } }
        public string Text
        {
            get => Step.Text;
            set { if (Step.Text == value) return; Step.Text = value; Raise(nameof(Text)); Edited?.Invoke(); }
        }

        public bool HasClick => Step.Click != null;
        public string ClickLabel => Step.IsMarked ? Lang.T("Klick ausblenden", "Hide click") : Lang.T("Klick zeigen", "Show click");
        internal int ThumbVersion;
        internal void ClickChanged() { Raise(nameof(HasClick)); Raise(nameof(ClickLabel)); }

        internal void Place(int number, int count)
        {
            (_number, _count) = (number, count);
            Raise(nameof(Number)); Raise(nameof(CanUp)); Raise(nameof(CanDown));
        }
    }

    /// <summary>Die aufgenommenen Schritte als Anleitung: Texte und Bilder ändern, speichern oder an die KI senden.</summary>
    public partial class GuideWindow : Window
    {
        /// <summary>Funde der letzten Prüfung. Hits null = die Prüfung ging nicht. Send = danach senden.</summary>
        private sealed record Pending(List<(StepView View, List<SensitiveHit> Hits)> Images, bool Send, int Template);

        private readonly ObservableCollection<StepView> _steps = new();
        private readonly Stack<(StepView View, int Index)> _deleted = new();
        private readonly Dictionary<StepView, EditorWindow> _editors = new();
        private Pending _pending;
        private bool _unsaved = true;

        internal GuideWindow(IEnumerable<GuideStep> steps)
        {
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
            PreviewKeyDown += OnKey;
            Activated += (_, _) => UpdateButtons(); // die gewählte KI kann sich inzwischen geändert haben
            foreach (var s in steps)
            {
                s.ShowClick &= App.Instance.Settings.GuideShowClicks;
                var view = new StepView(s);
                view.Edited = OnEdited;
                _steps.Add(view);
            }
            TitleBox.Text = FileNames.GuideTitle(_steps.Select(v => v.Step.App), DateTime.Now);
            List.ItemsSource = _steps;
            Renumber();
            ThumbsReady = LoadThumbs(_steps.ToList());
        }

        internal Task ThumbsReady { get; private set; }
        internal IReadOnlyList<StepView> Steps => _steps;
        internal bool IsWaiting => _pending != null;
        internal bool HasUnsavedChanges => _unsaved;
        private List<GuideStep> Model => _steps.Select(v => v.Step).ToList();
        private string GuideTitle => TitleBox.Text.Trim().Length > 0 ? TitleBox.Text.Trim() : Lang.T("Anleitung", "Guide");

        private static async Task LoadThumbs(IEnumerable<StepView> views)
        {
            foreach (var v in views)
            {
                int version = ++v.ThumbVersion;
                try
                {
                    var thumb = await Task.Run(() => GuideStep.Decode(v.Step.MarkedPng(), 600));
                    if (version == v.ThumbVersion) v.Thumb = thumb; // sonst ist schon eine neuere unterwegs
                }
                catch (Exception ex) { Log.Error("Vorschau eines Schritts", ex); }
            }
        }

        private void OnTitleChanged(object sender, TextChangedEventArgs e) => OnEdited();

        private void OnEdited()
        {
            _unsaved = true;
            SetPending(null); // die Funde gehören zum vorigen Stand
        }

        private void Renumber()
        {
            for (int i = 0; i < _steps.Count; i++) _steps[i].Place(i + 1, _steps.Count);
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            BtnSend.Content = Lang.T($"An {App.Instance.Ai.Name}", $"Send to {App.Instance.Ai.Name}");
            BtnSend.IsEnabled = BtnSendMenu.IsEnabled = BtnSave.IsEnabled = BtnCheck.IsEnabled = _steps.Count > 0;
            BtnClicks.Content = AnyMarked ? Lang.T("Klicks ausblenden", "Hide clicks") : Lang.T("Klicks zeigen", "Show clicks");
            BtnClicks.IsEnabled = _steps.Any(v => v.HasClick);
            BtnRestore.Visibility = _deleted.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Status.Text = _steps.Count == 1 ? Lang.T("1 Schritt", "1 step") : Lang.T($"{_steps.Count} Schritte", $"{_steps.Count} steps");
        }

        // ================= Schritte ändern =================

        private static StepView Of(object sender) => (StepView)((FrameworkElement)sender).DataContext;

        private void OnUp(object sender, RoutedEventArgs e) => Move(Of(sender), -1);
        private void OnDown(object sender, RoutedEventArgs e) => Move(Of(sender), 1);
        private void OnDelete(object sender, RoutedEventArgs e) => Delete(Of(sender));
        private void OnRestore(object sender, RoutedEventArgs e) => Restore();
        private void OnEdit(object sender, RoutedEventArgs e) => Edit(Of(sender));
        private void OnImageClick(object sender, MouseButtonEventArgs e) => Edit(Of(sender));

        private bool AnyMarked => _steps.Any(v => v.Step.IsMarked);

        private void OnToggleClicks(object sender, RoutedEventArgs e)
        {
            bool show = !AnyMarked;
            App.Instance.Settings.GuideShowClicks = show; // auch für die nächste Aufnahme
            App.Instance.Settings.Save();
            ShowClicks(show, _steps.Concat(_deleted.Select(d => d.View)).ToList());
        }

        private void OnToggleClick(object sender, RoutedEventArgs e)
        {
            var v = Of(sender);
            ShowClicks(!v.Step.IsMarked, new[] { v });
        }

        /// <summary>Kreist die Klickstellen ein oder nicht. Die Bilder selbst bleiben unverändert, es geht also jederzeit zurück.</summary>
        internal void ShowClicks(bool show, IReadOnlyList<StepView> views)
        {
            foreach (var v in views) { v.Step.ShowClick = show; v.ClickChanged(); }
            UpdateButtons();
            OnEdited();
            ThumbsReady = LoadThumbs(views);
        }

        internal void Move(StepView v, int by)
        {
            int from = _steps.IndexOf(v), to = from + by;
            if (from < 0 || to < 0 || to >= _steps.Count) return;
            _steps.Move(from, to);
            Renumber();
            OnEdited();
        }

        internal void Delete(StepView v)
        {
            if (_editors.TryGetValue(v, out var editor))
            {
                editor.Close();
                if (editor.IsVisible) return; // „Abbrechen“ gewählt
            }
            _deleted.Push((v, _steps.IndexOf(v)));
            _steps.Remove(v);
            Renumber();
            OnEdited();
        }

        internal void Restore()
        {
            if (_deleted.Count == 0) return;
            var (v, index) = _deleted.Pop();
            _steps.Insert(Math.Min(index, _steps.Count), v);
            Renumber();
            OnEdited();
        }

        /// <summary>Öffnet das Bild im Editor. Der Kreis ist dort nicht zu sehen, seine Stelle wandert aber mit.</summary>
        internal EditorWindow Edit(StepView v)
        {
            if (_editors.TryGetValue(v, out var open))
            {
                if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
                open.Activate();
                return open;
            }
            var editor = new EditorWindow(v.Step.Load(), click: v.Step.Click, apply: (img, click) =>
            {
                v.Step.Png = Img.Encode(img, "png");
                v.Step.Click = click;
                v.ClickChanged();
                UpdateButtons();
                OnEdited();
                ThumbsReady = LoadThumbs(new[] { v });
            });
            _editors[v] = editor;
            editor.Closed += (_, _) => _editors.Remove(v);
            editor.Show();
            return editor;
        }

        // ================= Speichern =================

        private void OnSave(object sender, RoutedEventArgs e) => SaveAs();

        private bool SaveAs()
        {
            if (_steps.Count == 0) return false;
            var s = App.Instance.Settings;
            try
            {
                Directory.CreateDirectory(s.SaveFolder);
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    InitialDirectory = s.SaveFolder,
                    // Immer ein freier Name, auch beim zweiten Speichern: überschrieben wird nur, was der Nutzer selbst auswählt
                    // Mit Endung, sonst hält Windows den Rest nach einem Punkt im Titel für eine
                    FileName = FileNames.ForGuide(s.SaveFolder, GuideTitle) + ".pdf",
                    DefaultExt = "pdf",
                    Filter = Lang.T("PDF-Dokument|*.pdf|Webseite (eine HTML-Datei)|*.html", "PDF document|*.pdf|Web page (a single HTML file)|*.html")
                };
                if (dlg.ShowDialog(this) != true) return false;
                Save(dlg.FileName);
                Toast.Show(Lang.T("Anleitung gespeichert", "Guide saved"), dlg.FileName, ToastKind.Success, 5);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Anleitung speichern", ex);
                Toast.Show(Lang.T("Nicht gespeichert", "Not saved"), ex.Message, ToastKind.Error, 7);
                return false;
            }
        }

        internal void Save(string path)
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                if (Path.GetExtension(path).ToLowerInvariant() is ".html" or ".htm") File.WriteAllText(path, Guide.ToHtml(GuideTitle, Model), new UTF8Encoding(false));
                else File.WriteAllBytes(path, Guide.ToPdf(GuideTitle, Model));
                _unsaved = false;
            }
            finally { Mouse.OverrideCursor = null; }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            foreach (var editor in _editors.Values.ToList())
            {
                editor.Close();
                if (editor.IsVisible) { e.Cancel = true; return; }
            }
            if (_unsaved && _steps.Count > 0 && !App.Instance.SuppressPrompts)
            {
                var answer = MessageBox.Show(this, Lang.T("Die Anleitung ist noch nicht gespeichert und nach dem Schließen weg.\n\nJetzt speichern?", "The guide has not been saved and will be gone after closing.\n\nSave it now?"),
                    "Glut", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                if (answer == MessageBoxResult.Cancel || answer == MessageBoxResult.Yes && !SaveAs()) e.Cancel = true;
            }
            base.OnClosing(e);
        }

        // ================= Prüfen & Senden =================

        private async void OnCheck(object sender, RoutedEventArgs e) => await Busy(async () =>
        {
            if (await Check(send: false, -1)) Toast.Show(Lang.T("Prüfung", "Check"), Lang.T("Keine sensiblen Daten gefunden.", "No sensitive data found."), ToastKind.Success);
        });

        private async void OnSend(object sender, RoutedEventArgs e) => await Send(App.Instance.Settings.DefaultTemplateIndex);

        private void OnSendMenu(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = BtnSendMenu, Placement = PlacementMode.Top };
            var none = new MenuItem { Header = Lang.T("Anleitung schreiben lassen", "Have a guide written") };
            none.Click += async (_, _) => await Send(-1);
            menu.Items.Add(none);
            var templates = App.Instance.Settings.Templates;
            for (int i = 0; i < templates.Count; i++)
            {
                int idx = i;
                var item = new MenuItem { Header = templates[i].Name };
                item.Click += async (_, _) => await Send(idx);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private async Task Send(int template)
        {
            if (_steps.Count == 0) return;
            if (_steps.Count > Guide.MaxStepsToSend)
            {
                Toast.Show(Lang.T("Zu viele Schritte", "Too many steps"), Lang.T($"An eine KI gehen höchstens {Guide.MaxStepsToSend} Schritte. Lösche einige oder speichere die Anleitung als PDF und lade sie dort hoch.",
                    $"You can send at most {Guide.MaxStepsToSend} steps to an AI. Delete some, or save the guide as a PDF and upload it there."), ToastKind.Error, 9);
                return;
            }
            await Busy(async () =>
            {
                if (App.Instance.Settings.CheckSensitiveBeforeSend && !await Check(send: true, template)) return;
                await Deliver(template);
            });
        }

        private async Task Busy(Func<Task> work)
        {
            IsEnabled = false;
            try { await work(); }
            catch (Exception ex)
            {
                Log.Error("Anleitung", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
            finally { IsEnabled = true; UpdateButtons(); }
        }

        private async Task Deliver(int template)
        {
            var templates = App.Instance.Settings.Templates;
            var prompt = template >= 0 && template < templates.Count ? templates[template].Text : null;
            var steps = Model;
            // Im UI-Thread: die Kopfzeilen im Sammelbild zeichnet WPF
            if (await App.Instance.SendToClaude(Guide.ToImages(steps), Guide.ToPrompt(GuideTitle, steps, prompt)) == SendResult.Pasted) _unsaved = false;
        }

        /// <summary>Prüft Titel, Beschreibungen und Bilder. false = der Nutzer entscheidet erst in der Hinweisleiste.</summary>
        internal async Task<bool> Check(bool send, int template)
        {
            SetPending(null);
            var found = new List<(StepView View, List<SensitiveHit> Hits)>();
            try
            {
                foreach (var v in _steps.ToList())
                {
                    Status.Text = Lang.T($"Prüfe Schritt {v.Number} von {_steps.Count} …", $"Checking step {v.Number} of {_steps.Count} …");
                    // Ohne Klick-Markierung, damit sie keinen Text verdeckt
                    var hits = Ocr.FindSensitive(await Ocr.RecognizeAsync(v.Step.Load()));
                    if (hits.Count > 0) found.Add((v, hits));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Prüfung der Anleitung", ex);
                SetPending(new Pending(null, send, template), Lang.T($"// Die Prüfung auf sensible Daten hat nicht funktioniert ({ex.Message})", $"// The check for sensitive data did not work ({ex.Message})"));
                return false;
            }
            finally { UpdateButtons(); }

            var texts = _steps.Select(v => v.Text).Append(TitleBox.Text).Select(t => TextCheck.Find(t)).ToList();
            int total = found.Sum(f => f.Hits.Count) + texts.Sum(t => t.Count);
            if (total == 0) return true;
            var kinds = string.Join(", ", found.SelectMany(f => f.Hits).Select(h => h.Kind).Concat(texts.SelectMany(t => t).Select(t => t.Kind)).Select(Lang.Kind).Distinct());
            SetPending(new Pending(found, send, template), Lang.T($"// {total} sensible Stelle{(total == 1 ? "" : "n")} in Bildern und Texten: {kinds}", $"// {total} sensitive item{(total == 1 ? "" : "s")} in images and texts: {kinds}"));
            return false;
        }

        private void SetPending(Pending pending, string text = "")
        {
            _pending = pending;
            BannerText.Text = text;
            Banner.Visibility = pending == null ? Visibility.Collapsed : Visibility.Visible;
            if (pending == null) return;
            BtnRedact.Content = pending.Send ? Lang.T("Schwärzen & senden", "Redact & send") : Lang.T("Schwärzen", "Redact");
            BtnRedact.Visibility = pending.Images == null ? Visibility.Collapsed : Visibility.Visible;
            BtnAnyway.Visibility = pending.Send ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnCancelPending(object sender, RoutedEventArgs e) => SetPending(null);

        private async void OnSendAnyway(object sender, RoutedEventArgs e)
        {
            if (_pending is not { Send: true } p) return;
            SetPending(null);
            await Busy(() => Deliver(p.Template));
        }

        private async void OnRedact(object sender, RoutedEventArgs e)
        {
            if (_pending is not { Images: not null } p) return;
            await Busy(async () =>
            {
                RedactPending();
                if (p.Send) await Deliver(p.Template);
            });
        }

        /// <summary>Schwärzt die Funde in der Anleitung selbst, gilt also auch für gespeicherte Dateien.</summary>
        internal void RedactPending()
        {
            var images = _pending.Images;
            foreach (var (view, hits) in images) view.Step.Redact(hits.Select(h => h.Box));
            foreach (var v in _steps) v.Text = TextCheck.Replace(v.Text, TextCheck.Find(v.Text));
            TitleBox.Text = TextCheck.Replace(TitleBox.Text, TextCheck.Find(TitleBox.Text));
            OnEdited();
            ThumbsReady = LoadThumbs(images.Select(i => i.View).ToList());
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.S) SaveAs();
            else if (e.Key == Key.Enter) OnSend(this, null);
            else return;
            e.Handled = true;
        }
    }
}
