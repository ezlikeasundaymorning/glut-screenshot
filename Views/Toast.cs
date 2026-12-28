using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Glut.Views
{
    public enum ToastKind { Info, Success, Error }

    /// <summary>Kleine Meldung unten rechts im Terminal-Stil. Stiehlt keinen Fokus.</summary>
    public class Toast : Window
    {
        private static Toast _current;
        private readonly TextBlock _title, _message;
        private readonly Border _frame;
        private readonly DispatcherTimer _timer = new();
        /// <summary>Läuft beim Anklicken; ohne Aktion schließt der Klick nur die Meldung.</summary>
        private Action _onClick;

        private Toast()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Focusable = false;

            _title = new TextBlock { FontFamily = R<FontFamily>("Mono"), FontSize = 12, Foreground = R<Brush>("Accent") };
            _message = new TextBlock { FontSize = 13, Foreground = R<Brush>("Text"), TextWrapping = TextWrapping.Wrap, MaxWidth = 340, Margin = new Thickness(0, 4, 0, 0) };
            var stack = new StackPanel();
            stack.Children.Add(_title);
            stack.Children.Add(_message);
            _frame = new Border
            {
                Background = R<Brush>("Bar"),
                BorderBrush = R<Brush>("Accent"),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Padding = new Thickness(14, 10, 18, 12),
                Child = stack,
                MinWidth = 260,
                Effect = null
            };
            var outer = new Border { BorderBrush = R<Brush>("Line"), BorderThickness = new Thickness(1), Child = _frame };
            Content = outer;

            _timer.Tick += (_, _) => { _timer.Stop(); Close(); };
            MouseLeftButtonUp += (_, _) =>
            {
                var action = _onClick;
                Close();
                action?.Invoke();
            };
            Loaded += (_, _) => Place();
            SizeChanged += (_, _) => Place();
            Closed += (_, _) => { if (_current == this) _current = null; };
        }

        private static T R<T>(string key) => (T)Application.Current.Resources[key];

        private void Place()
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 16;
            Top = wa.Bottom - ActualHeight - 16;
        }

        public static Toast Show(string title, string message, ToastKind kind = ToastKind.Info, double seconds = 3.5)
        {
            var t = _current ?? new Toast();
            _current = t;
            t.Update(title, message, kind);
            if (!t.IsVisible) t.Show();
            t._timer.Stop();
            if (seconds > 0)
            {
                t._timer.Interval = TimeSpan.FromSeconds(seconds);
                t._timer.Start();
            }
            return t;
        }

        public void Update(string title, string message, ToastKind kind = ToastKind.Info, Action onClick = null)
        {
            _onClick = onClick;
            Cursor = onClick == null ? null : System.Windows.Input.Cursors.Hand;
            _title.Text = "// " + title;
            _message.Text = message;
            var brush = kind switch
            {
                ToastKind.Success => R<Brush>("Success"),
                ToastKind.Error => R<Brush>("Error"),
                _ => R<Brush>("Accent")
            };
            _frame.BorderBrush = brush;
            _title.Foreground = brush;
        }

        public void CloseAfter(double seconds)
        {
            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(seconds);
            _timer.Start();
        }

        /// <summary>Blendet eine noch sichtbare Meldung aus, damit sie nicht mit auf eine Aufnahme kommt.</summary>
        public static void HideCurrent() => Hide(_current);

        public static void Hide(Toast t)
        {
            if (t != null && t.IsVisible) t.Close();
        }
    }
}
