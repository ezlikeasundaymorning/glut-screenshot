using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Glut.Core;

namespace Glut.Views
{
    /// <summary>
    /// Eingabefeld, das die gedrückte Tastenkombination direkt aufzeichnet.
    /// Rücktaste/Entf ohne Modifikator = Hotkey entfernen, Esc = Aufnahme abbrechen.
    /// </summary>
    public class HotkeyBox : TextBox
    {
        private HotkeyBinding _binding = new();
        private HotkeyBinding _before;

        public event Action<HotkeyBox> BindingChanged;

        public HotkeyBinding Binding
        {
            get => _binding;
            set { _binding = value?.Clone() ?? new HotkeyBinding(); Text = _binding.ToString(); }
        }

        public HotkeyBox()
        {
            // Abgeleitete Steuerelemente erben den dunklen TextBox-Stil nicht automatisch
            SetResourceReference(StyleProperty, typeof(TextBox));
            VerticalAlignment = VerticalAlignment.Center;
            IsReadOnly = true;
            IsReadOnlyCaretVisible = false;
            Cursor = Cursors.Hand;
            Width = 210;
            ToolTip = Lang.T("Klicken und gewünschte Tastenkombination drücken", "Click and press the key combination you want");
            // Während der Aufnahme alle globalen Hotkeys abmelden, sonst fängt Windows die Kombination ab
            GotKeyboardFocus += (_, _) =>
            {
                _before = _binding.Clone();
                Text = Lang.T("Tasten drücken …", "Press keys …");
                App.Instance.Hotkeys.UnregisterAll();
            };
            LostKeyboardFocus += (_, _) =>
            {
                Text = _binding.ToString();
                App.Instance.RegisterHotkeys();
            };
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.ImeProcessed || key == Key.DeadCharProcessed) return;

            var mods = Keyboard.Modifiers;
            bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);

            if (key == Key.Escape && mods == ModifierKeys.None) { _binding = _before ?? _binding; MoveFocusAway(); return; }
            if ((key == Key.Back || key == Key.Delete) && mods == ModifierKeys.None && !win)
            {
                _binding = new HotkeyBinding();
                BindingChanged?.Invoke(this);
                MoveFocusAway();
                return;
            }

            // Nur Modifikatoren gedrückt → als Vorschau anzeigen
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            {
                Text = Preview(mods, win) + "…";
                return;
            }

            Commit(key, mods, win);
        }

        // Die Druck-Taste meldet Windows nur beim Loslassen
        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Snapshot)
            {
                e.Handled = true;
                Commit(key, Keyboard.Modifiers, Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin));
            }
        }

        private void Commit(Key key, ModifierKeys mods, bool win)
        {
            uint m = 0;
            if (mods.HasFlag(ModifierKeys.Control)) m |= Native.MOD_CONTROL;
            if (mods.HasFlag(ModifierKeys.Shift)) m |= Native.MOD_SHIFT;
            if (mods.HasFlag(ModifierKeys.Alt)) m |= Native.MOD_ALT;
            if (win) m |= Native.MOD_WIN;

            // Ohne Modifikator nur F-Tasten, Druck, Pause und Rollen erlauben – sonst wäre z. B. „A“ systemweit blockiert
            bool standalone = key == Key.Snapshot || key == Key.Pause || key == Key.Scroll || (key >= Key.F1 && key <= Key.F24);
            if (m == 0 && !standalone)
            {
                Text = Lang.T("Bitte mit Strg, Alt, Umschalt oder Win kombinieren", "Please combine with Ctrl, Alt, Shift or Win");
                return;
            }

            _binding = new HotkeyBinding(m, (uint)KeyInterop.VirtualKeyFromKey(key));
            // Erst prüfen lassen (Hotkeys sind während der Aufnahme abgemeldet), dann Fokus abgeben
            BindingChanged?.Invoke(this);
            MoveFocusAway();
        }

        private static string Preview(ModifierKeys mods, bool win)
        {
            var s = "";
            if (mods.HasFlag(ModifierKeys.Control)) s += Lang.T("Strg+", "Ctrl+");
            if (mods.HasFlag(ModifierKeys.Shift)) s += Lang.T("Umschalt+", "Shift+");
            if (mods.HasFlag(ModifierKeys.Alt)) s += "Alt+";
            if (win) s += "Win+";
            return s;
        }

        private void MoveFocusAway()
        {
            Text = _binding.ToString();
            var scope = FocusManager.GetFocusScope(this);
            FocusManager.SetFocusedElement(scope, null);
            Keyboard.ClearFocus();
        }
    }
}
