using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>Erkannter Text: prüfen, verbessern, kopieren oder ohne Bild an die KI senden.</summary>
    public partial class TextWindow : Window
    {
        private readonly List<SensitiveHit> _known;
        /// <summary>Stand, der schon in der Zwischenablage oder bei der KI ist; davon abweichende Änderungen gingen beim Schließen verloren.</summary>
        private string _handedOver;
        /// <summary>Vorlage, mit der nach der Entscheidung in der Hinweisleiste gesendet wird.</summary>
        private int? _pendingTemplate;

        public TextWindow(string text, List<SensitiveHit> known)
        {
            InitializeComponent();
            Icon = AppIcon.WindowIcon;
            SourceInitialized += (_, _) => Native.UseDarkTitleBar(new WindowInteropHelper(this).Handle);
            _known = known;
            Box.IsUndoEnabled = false; // der Anfangstext soll sich nicht wegrückgängigmachen lassen
            Box.Text = _handedOver = text;
            Box.IsUndoEnabled = true;
            PreviewKeyDown += OnKey;
            Activated += (_, _) => ShowTarget(); // die gewählte KI kann sich inzwischen geändert haben
            Loaded += (_, _) => Box.Focus();
            ShowTarget();
        }

        internal string Text => Box.Text;
        internal bool IsWaiting => _pendingTemplate != null;

        private void ShowTarget() => BtnSend.Content = Lang.T($"Text an {App.Instance.Ai.Name}", $"Send text to {App.Instance.Ai.Name}");

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            SetPending(null); // die Hinweisleiste gehört zum vorigen Stand
            int words = Box.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;
            Status.Text = Lang.T($"{words} Wörter · {Box.Text.Length} Zeichen", $"{words} words · {Box.Text.Length} characters");
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (Box.Text != _handedOver && Box.Text.Trim().Length > 0 && !App.Instance.SuppressPrompts
                && MessageBox.Show(this, Lang.T("Deine Änderungen am Text gehen verloren. Trotzdem schließen?", "Your changes to the text will be lost. Close anyway?"),
                    "Glut", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                e.Cancel = true;
            base.OnClosing(e);
        }

        // ================= Bearbeiten =================

        /// <summary>Ersetzt einen Bereich so, dass Strg+Z ihn zurückholt (Box.Text = … würde den Verlauf löschen).</summary>
        private void Put(int start, int length, string text)
        {
            Box.Select(start, length);
            Box.SelectedText = text;
        }

        private void OnJoin(object sender, RoutedEventArgs e) { JoinLines(); Box.Focus(); }

        internal void JoinLines()
        {
            bool part = Box.SelectionLength > 0;
            int start = part ? Box.SelectionStart : 0, length = part ? Box.SelectionLength : Box.Text.Length;
            var old = Box.Text.Substring(start, length);
            var joined = TextCheck.JoinLines(old);
            if (joined == old) return;
            Put(start, length, joined);
            if (!part) Box.Select(0, 0);
        }

        private void OnReplace(object sender, RoutedEventArgs e)
        {
            int n = ReplaceSensitive();
            if (n == 0) Toast.Show(Lang.T("Nichts gefunden", "Nothing found"), Lang.T("Im Text stehen keine erkennbaren sensiblen Daten.", "The text contains no recognizable sensitive data."), ToastKind.Info, 4);
            else Toast.Show(Lang.T("Ersetzt", "Replaced"), Lang.T($"{n} Stelle{(n == 1 ? "" : "n")} durch Platzhalter ersetzt. Strg+Z macht es rückgängig.", $"{n} item{(n == 1 ? "" : "s")} replaced with placeholders. Ctrl+Z undoes it."), ToastKind.Success, 4);
            Box.Focus();
        }

        /// <summary>Ersetzt alle Funde durch Platzhalter und gibt ihre Zahl zurück.</summary>
        internal int ReplaceSensitive()
        {
            int total = 0;
            // Ein Platzhalter kann neue Grenzen schaffen: noch einmal nachsehen, bis nichts mehr übrig ist
            for (int pass = 0; pass < 4; pass++)
            {
                var hits = TextCheck.Find(Box.Text, _known);
                if (hits.Count == 0) break;
                total += hits.Count;
                Put(0, Box.Text.Length, TextCheck.Replace(Box.Text, hits));
                Box.Select(0, 0);
            }
            return total;
        }

        private void OnCopy(object sender, RoutedEventArgs e)
        {
            if (Box.Text.Length == 0) return;
            try
            {
                PrivateClipboard.Retry(() => Clipboard.SetText(Box.Text));
                _handedOver = Box.Text;
                Toast.Show(Lang.T("Text kopiert", "Text copied"), Status.Text, ToastKind.Success);
            }
            catch (Exception ex) { Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6); }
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
            if (Box.Text.Trim().Length > 0 && CheckBeforeSend(template)) await Deliver(template);
        }

        /// <summary>false = es gibt Funde; dann entscheidet der Nutzer in der Hinweisleiste.</summary>
        internal bool CheckBeforeSend(int template)
        {
            SetPending(null);
            if (!App.Instance.Settings.CheckSensitiveBeforeSend) return true;
            var hits = TextCheck.Find(Box.Text, _known);
            if (hits.Count == 0) return true;
            Box.Select(hits[0].Start, hits[0].End - hits[0].Start); // die erste Stelle zeigen
            var kinds = string.Join(", ", hits.Select(h => Lang.Kind(h.Kind)).Distinct());
            SetPending(template, Lang.T($"// {hits.Count} sensible Stelle{(hits.Count == 1 ? "" : "n")}: {kinds}", $"// {hits.Count} sensitive item{(hits.Count == 1 ? "" : "s")}: {kinds}"));
            return false;
        }

        private void SetPending(int? template, string text = "")
        {
            _pendingTemplate = template;
            BannerText.Text = text;
            Banner.Visibility = template == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private async void OnReplaceAndSend(object sender, RoutedEventArgs e)
        {
            if (_pendingTemplate is not { } template) return;
            ReplaceSensitive();
            if (CheckBeforeSend(template)) await Deliver(template);
        }

        private async void OnSendAnyway(object sender, RoutedEventArgs e)
        {
            if (_pendingTemplate is not { } template) return;
            SetPending(null);
            await Deliver(template);
        }

        private void OnCancelSend(object sender, RoutedEventArgs e) => SetPending(null);

        private async Task Deliver(int template)
        {
            var templates = App.Instance.Settings.Templates;
            var prompt = template >= 0 && template < templates.Count ? templates[template].Text : null;
            var text = Box.Text;
            IsEnabled = false;
            try
            {
                if (await App.Instance.SendText(TextCheck.WithPrompt(prompt, text)) != SendResult.Pasted) return;
                _handedOver = text;
                Close();
            }
            catch (Exception ex)
            {
                Log.Error("Text senden", ex);
                Toast.Show(Lang.T("Fehler", "Error"), ex.Message, ToastKind.Error, 6);
            }
            finally { IsEnabled = true; }
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && IsWaiting) SetPending(null);
            else if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) OnSend(this, null);
            else return;
            e.Handled = true;
        }
    }
}
