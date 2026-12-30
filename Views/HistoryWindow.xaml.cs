using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>Ein Eintrag im Verlaufsfenster.</summary>
    public sealed record ShotView(int Id, ImageSource Thumb, string Caption, string Note);

    /// <summary>Die letzten Screenshots: wieder öffnen, entfernen oder mehrere auf einmal an die KI senden.</summary>
    public partial class HistoryWindow : Window
    {
        /// <summary>Wartet auf die Entscheidung in der Hinweisleiste.</summary>
        private sealed record PendingSend(List<BitmapSource> Images, List<List<SensitiveHit>> Hits, int Template);
        private PendingSend _pending;
        private bool _refreshing;

        private static ShotHistory History => App.Instance.History;

        public HistoryWindow()
        {
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
            PreviewKeyDown += OnKey;
            Activated += (_, _) => UpdateButtons(); // die gewählte KI kann sich inzwischen geändert haben
            History.Changed += OnHistoryChanged;
            Closed += (_, _) => { History.Changed -= OnHistoryChanged; _searchRun++; };
            Refresh();
        }

        private List<int> SelectedIds => List.SelectedItems.Cast<ShotView>().Select(v => v.Id).ToList();

        private void Refresh()
        {
            var keep = SelectedIds;
            _refreshing = true;
            var views = History.Shots.Where(s => _found == null || _found.Contains(s.Id)).Select(s =>
            {
                var img = s.Image;
                return new ShotView(s.Id, Img.FitWithin(img, 460), $"{s.At:HH:mm:ss} · {img.PixelWidth} × {img.PixelHeight}",
                    s.Editor != null ? Lang.T("im Editor offen", "open in the editor") : " ");
            }).ToList();
            List.ItemsSource = views;
            foreach (var v in views.Where(v => keep.Contains(v.Id))) List.SelectedItems.Add(v);
            _refreshing = false;
            if (!SelectedIds.ToHashSet().SetEquals(keep)) SetPending(null);
            EmptyText.Text = _found != null ? Lang.T("Kein Screenshot mit diesem Text.", "No screenshot contains this text.") : Lang.T("Noch keine Screenshots seit dem Start von Glut.", "No screenshots since Glut was started.");
            EmptyText.Visibility = views.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateButtons();
        }

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshing) return;
            SetPending(null); // die Hinweisleiste gehört zur vorigen Auswahl
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            int n = List.SelectedItems.Count;
            var ai = App.Instance.Ai.Name;
            BtnSend.Content = n > 1 ? Lang.T($"{n} Bilder an {ai}", $"Send {n} images to {ai}") : Lang.T($"An {ai}", $"Send to {ai}");
            BtnSend.IsEnabled = BtnSendMenu.IsEnabled = BtnRemove.IsEnabled = BtnPin.IsEnabled = BtnText.IsEnabled = BtnSave.IsEnabled = n > 0;
            BtnOpen.IsEnabled = n == 1;
            BtnCompare.IsEnabled = n >= 2 && n <= Collage.MaxImages;
            BtnClear.IsEnabled = History.Shots.Count > 0;
            Status.Text = n > 0 ? Lang.T($"{n} von {List.Items.Count} ausgewählt", $"{n} of {List.Items.Count} selected")
                : List.Items.Count > 0 ? Lang.T("Klicken = auswählen, ziehen = in andere Apps", "Click to select, drag into other apps") : "";
        }

        /// <summary>Für den Selbsttest: wählt Einträge aus.</summary>
        internal void Select(IEnumerable<int> ids)
        {
            var set = ids.ToHashSet();
            List.UnselectAll();
            foreach (var v in List.Items.Cast<ShotView>().Where(v => set.Contains(v.Id)).ToList()) List.SelectedItems.Add(v);
        }

        // ================= Suchen =================

        private HashSet<int> _found; // Treffer der Suche, null = es wird nicht gesucht
        private int _searchRun;      // eine neue Eingabe macht die laufende Suche ungültig
        /// <summary>Läuft, bis die letzte Eingabe gesucht ist.</summary>
        internal Task Searching { get; private set; } = Task.CompletedTask;

        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Searching = Search();
        }

        private void OnHistoryChanged()
        {
            Refresh();
            if (_found != null || SearchBox.Text.Trim().Length > 0) Searching = Search();
        }

        /// <summary>Liest die Screenshots erst jetzt und zeigt nur die mit allen Suchwörtern. Ausgeblendete sind nicht mehr ausgewählt.</summary>
        private async Task Search()
        {
            int run = ++_searchRun;
            var query = SearchBox.Text.Trim();
            HashSet<int> found = null;
            if (query.Length > 0)
            {
                await Task.Delay(250); // nicht bei jedem Buchstaben
                if (run != _searchRun) return;
                Status.Text = Lang.T("Lese Screenshots …", "Reading screenshots …");
                try
                {
                    found = new HashSet<int>();
                    foreach (var shot in History.Shots.ToList())
                    {
                        var text = await shot.ReadText();
                        if (run != _searchRun) return;
                        if (ShotSearch.Matches(text, query)) found.Add(shot.Id);
                    }
                }
                catch (Exception ex)
                {
                    if (run != _searchRun) return;
                    found = null;
                    Log.Error("Suche im Verlauf", ex);
                    Toast.Show(Lang.T("Suche nicht möglich", "Search not possible"), ex.Message, ToastKind.Error, 6);
                }
            }
            _found = found;
            Refresh();
        }

        // ================= Öffnen & Entfernen =================

        private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && sender is ListBoxItem { DataContext: ShotView v }) Open(v.Id);
        }

        private void OnOpen(object sender, RoutedEventArgs e) => Open(SelectedIds.First());

        internal static void Open(int id)
        {
            var shot = History.Find(id);
            if (shot == null) return;
            if (shot.Editor == null) { new EditorWindow(shot.Image).Show(); return; }
            if (shot.Editor.WindowState == WindowState.Minimized) shot.Editor.WindowState = WindowState.Normal;
            shot.Editor.Activate();
        }

        /// <summary>Speichert die ausgewählten Screenshots im Speicherordner, ohne vorhandene Dateien zu überschreiben.</summary>
        internal List<string> SaveSelected()
        {
            var s = App.Instance.Settings;
            System.IO.Directory.CreateDirectory(s.SaveFolder);
            var paths = new List<string>();
            foreach (var shot in SelectedIds.Select(History.Find).Where(x => x != null).OrderBy(x => x.At).ThenBy(x => x.Id))
            {
                var path = EditorWindow.FreePath(System.IO.Path.Combine(s.SaveFolder, FileNames.For(s, shot.At)), null);
                System.IO.File.WriteAllBytes(path, Img.Encode(shot.Image, s.Format, s.JpegQuality));
                paths.Add(path);
            }
            return paths;
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            try
            {
                var paths = SaveSelected();
                if (paths.Count == 0) return;
                Toast.Show(paths.Count == 1 ? Lang.T("Gespeichert", "Saved") : Lang.T($"{paths.Count} Bilder gespeichert", $"{paths.Count} images saved"),
                    paths.Count == 1 ? paths[0] : App.Instance.Settings.SaveFolder, ToastKind.Success, 4);
            }
            catch (Exception ex)
            {
                Log.Error("Speichern aus dem Verlauf", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
        }

        private Point? _dragFrom;
        private int _dragId;

        private void OnItemMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not ListBoxItem { DataContext: ShotView v }) return;
            _dragFrom = e.GetPosition(this);
            _dragId = v.Id;
        }

        /// <summary>Zieht den angefassten Screenshot heraus, zusammen mit allen ausgewählten.</summary>
        private void OnListMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) { _dragFrom = null; return; }
            if (_dragFrom is not Point from || !DragOut.IsDrag(from, e.GetPosition(this))) return;
            _dragFrom = null;
            e.Handled = true;
            Select(SelectedIds.Append(_dragId)); // das Anfassen hat ihn eventuell gerade abgewählt
            try
            {
                var images = SelectedIds.Select(History.Find).Where(s => s != null).OrderBy(s => s.At).ThenBy(s => s.Id).Select(s => (s.Image, s.At)).ToList();
                if (images.Count > 0) DragOut.Start(List, images, App.Instance.Settings);
            }
            catch (Exception ex)
            {
                Log.Error("Herausziehen aus dem Verlauf", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
        }

        private void OnPin(object sender, RoutedEventArgs e)
        {
            foreach (var shot in SelectedIds.Select(History.Find).Where(s => s != null)) new PinWindow(shot.Image).Show();
        }

        /// <summary>Die ausgewählten Screenshots in einem Bild, ältester zuerst und mit allen Schwärzungen. null = zu groß.</summary>
        internal BitmapSource CompareSelected() =>
            Collage.Compare(SelectedIds.Select(History.Find).Where(s => s != null).OrderBy(s => s.At).ThenBy(s => s.Id)
                .Select((s, i) => (s.Image, $"{i + 1} · {s.At:HH:mm:ss}")).ToList());

        private void OnCompare(object sender, RoutedEventArgs e)
        {
            var joined = CompareSelected();
            if (joined == null)
                Toast.Show(Lang.T("Zu groß", "Too large"), Lang.T("Zusammen wären die Bilder zu groß. Wähle weniger oder kleinere Screenshots.", "Together the images would be too large. Select fewer or smaller screenshots."), ToastKind.Error, 6);
            else new EditorWindow(joined).Show();
        }

        /// <summary>Text der ausgewählten Screenshots, ältester zuerst; bei mehreren steht über jedem die Uhrzeit.</summary>
        internal async Task<RecognizedText> ReadSelected()
        {
            var shots = SelectedIds.Select(History.Find).Where(s => s != null).OrderBy(s => s.At).ThenBy(s => s.Id).Select(s => (s.At, s.Image)).ToList();
            var parts = new List<string>();
            var tables = new List<string>();
            var rows = new List<List<TableRow>>();
            bool anyTable = false;
            var known = new List<SensitiveHit>();
            foreach (var (at, image) in shots)
            {
                var read = await RecognizedText.ReadAsync(image);
                if (string.IsNullOrWhiteSpace(read.Text)) continue;
                known.AddRange(read.Known);
                anyTable |= read.Table != null;
                rows.Add(read.Rows);
                var head = shots.Count > 1 ? $"--- {at:HH:mm:ss} ---\r\n" : "";
                parts.Add(head + read.Text);
                tables.Add(head + (read.Table ?? read.Text));
            }
            var text = string.Join("\r\n\r\n", parts);
            // Dieselbe Liste in mehreren Bildern: als eine Tabelle zeigen. Der normale Text enthält weiterhin alles.
            if (rows.Count > 1 && TableMerge.Join(rows) is { } joined)
                return new RecognizedText(text, known, OcrTable.ToMarkdown(joined.Rows.Select(r => r.Cells).ToList())) { Rows = joined.Rows, Dropped = joined.Dropped };
            return new RecognizedText(text, known, anyTable ? string.Join("\r\n\r\n", tables) : null) { Rows = rows.Count == 1 ? rows[0] : null };
        }

        private async void OnText(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            try
            {
                var read = await ReadSelected();
                if (read.Text.Length == 0) Toast.Show(Lang.T("Texterkennung", "Text recognition"), Lang.T("Kein Text gefunden.", "No text found."), ToastKind.Error, 5);
                else App.OpenText(read);
            }
            catch (Exception ex)
            {
                Log.Error("Text aus dem Verlauf", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
            finally { IsEnabled = true; }
        }

        private void OnRemove(object sender, RoutedEventArgs e) => Remove(SelectedIds);
        private void OnClear(object sender, RoutedEventArgs e) => Remove(History.Shots.Select(s => s.Id).ToList());

        private static void Remove(List<int> ids)
        {
            History.Remove(ids);
            if (ids.Any(id => History.Find(id) != null))
                Toast.Show(Lang.T("Noch im Editor offen", "Still open in the editor"), Lang.T("Was in einem Editor offen ist, bleibt im Verlauf, bis du ihn schließt.", "Images that are open in an editor stay in the history until you close it."), ToastKind.Info, 5);
        }

        // ================= Senden =================

        private async void OnSend(object sender, RoutedEventArgs e) => await Send(App.Instance.Settings.DefaultTemplateIndex);

        private void OnSendMenu(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = BtnSendMenu, Placement = PlacementMode.Top };
            var none = new MenuItem { Header = Lang.T("ohne Begleittext", "without a prompt") };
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
            if (List.SelectedItems.Count == 0) return;
            IsEnabled = false;
            try
            {
                var images = await PrepareSend(template);
                if (images != null) await Deliver(images, template);
            }
            catch (Exception ex) { Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6); }
            finally { IsEnabled = true; }
        }

        /// <summary>
        /// Die ausgewählten Bilder, ältestes zuerst, nach der Prüfung auf sensible Daten.
        /// null = es gibt Funde oder die Prüfung ging nicht; dann entscheidet der Nutzer in der Hinweisleiste.
        /// </summary>
        internal async Task<List<BitmapSource>> PrepareSend(int template)
        {
            SetPending(null);
            var images = SelectedIds.Select(History.Find).Where(s => s != null).OrderBy(s => s.At).ThenBy(s => s.Id).Select(s => s.Image).ToList();
            if (!App.Instance.Settings.CheckSensitiveBeforeSend) return images;

            var hits = new List<List<SensitiveHit>>();
            try
            {
                foreach (var img in images) hits.Add(Ocr.FindSensitive(await Ocr.RecognizeAsync(img)));
            }
            catch (Exception ex)
            {
                SetPending(new PendingSend(images, null, template), Lang.T($"// Nicht gesendet: Die Prüfung auf sensible Daten hat nicht funktioniert ({ex.Message})", $"// Not sent: the check for sensitive data did not work ({ex.Message})"));
                return null;
            }
            int total = hits.Sum(h => h.Count), affected = hits.Count(h => h.Count > 0);
            if (total == 0) return images;
            var kinds = string.Join(", ", hits.SelectMany(h => h).Select(h => Lang.Kind(h.Kind)).Distinct());
            SetPending(new PendingSend(images, hits, template), Lang.T($"// {total} sensible Stelle{(total == 1 ? "" : "n")} in {affected} von {images.Count} Bild{(images.Count == 1 ? "" : "ern")}: {kinds}",
                $"// {total} sensitive item{(total == 1 ? "" : "s")} in {affected} of {images.Count} image{(images.Count == 1 ? "" : "s")}: {kinds}"));
            return null;
        }

        private void SetPending(PendingSend pending, string text = "")
        {
            _pending = pending;
            BannerText.Text = text;
            BtnRedactSend.Visibility = pending?.Hits == null ? Visibility.Collapsed : Visibility.Visible;
            Banner.Visibility = pending == null ? Visibility.Collapsed : Visibility.Visible;
        }

        internal bool IsWaiting => _pending != null;

        /// <summary>Die wartenden Bilder mit geschwärzten Funden.</summary>
        internal List<BitmapSource> RedactPending() =>
            _pending.Images.Select((img, i) => _pending.Hits[i].Count == 0 ? img : Img.FillBlack(img, _pending.Hits[i].Select(h => h.Box))).ToList();

        private async void OnRedactAndSend(object sender, RoutedEventArgs e)
        {
            if (_pending?.Hits != null) await DeliverPending(RedactPending(), _pending.Template);
        }

        private async void OnSendAnyway(object sender, RoutedEventArgs e)
        {
            if (_pending != null) await DeliverPending(_pending.Images, _pending.Template);
        }

        private void OnCancelSend(object sender, RoutedEventArgs e) => SetPending(null);

        private async Task DeliverPending(List<BitmapSource> images, int template)
        {
            SetPending(null);
            IsEnabled = false;
            try { await Deliver(images, template); }
            catch (Exception ex) { Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6); }
            finally { IsEnabled = true; }
        }

        private async Task Deliver(List<BitmapSource> images, int template)
        {
            var templates = App.Instance.Settings.Templates;
            var prompt = template >= 0 && template < templates.Count ? templates[template].Text : null;
            if (await App.Instance.SendToClaude(images, prompt) == SendResult.Pasted) Close();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            bool typing = SearchBox.IsKeyboardFocused;
            if (e.Key == Key.Escape && SearchBox.Text.Length > 0) SearchBox.Clear();
            else if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); SearchBox.SelectAll(); }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) OnSave(this, null);
            else if (e.Key == Key.Delete && !typing && List.SelectedItems.Count > 0) Remove(SelectedIds);
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) OnSend(this, null);
            else return;
            e.Handled = true;
        }
    }
}
