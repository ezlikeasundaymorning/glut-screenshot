using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Glut.Core
{
    /// <summary>
    /// Registriert systemweite Hotkeys über ein unsichtbares Nachrichtenfenster.
    /// Funktioniert, solange die App läuft – auch nur im Hintergrund.
    /// </summary>
    public sealed class HotkeyManager : IDisposable
    {
        private readonly HwndSource _source;
        private readonly Dictionary<int, string> _idToAction = new();
        private int _nextId = 1;

        public event Action<string> Pressed;

        public HotkeyManager()
        {
            var p = new HwndSourceParameters("GlutHotkeys") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) }; // HWND_MESSAGE
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && _idToAction.TryGetValue(wParam.ToInt32(), out var action))
            {
                handled = true;
                Pressed?.Invoke(action);
            }
            return IntPtr.Zero;
        }

        /// <summary>Registriert einen Hotkey. Gibt false zurück, wenn er schon belegt ist.</summary>
        public bool Register(string action, HotkeyBinding binding)
        {
            if (binding == null || binding.IsEmpty) return true;
            int id = _nextId++;
            if (!Native.RegisterHotKey(_source.Handle, id, binding.Modifiers | Native.MOD_NOREPEAT, binding.Key))
                return false;
            _idToAction[id] = action;
            return true;
        }

        /// <summary>Für den Selbsttest: stellt die Nachricht nach, die Windows beim Drücken schickt.</summary>
        internal void SimulatePress(string action)
        {
            bool handled = false;
            WndProc(_source.Handle, Native.WM_HOTKEY, new IntPtr(_idToAction.First(kv => kv.Value == action).Key), IntPtr.Zero, ref handled);
        }

        public void Unregister(string action)
        {
            foreach (var id in _idToAction.Where(kv => kv.Value == action).Select(kv => kv.Key).ToList())
            {
                Native.UnregisterHotKey(_source.Handle, id);
                _idToAction.Remove(id);
            }
        }

        public void UnregisterAll()
        {
            foreach (var id in _idToAction.Keys) Native.UnregisterHotKey(_source.Handle, id);
            _idToAction.Clear();
        }

        /// <summary>
        /// Prüft, ob eine Kombination frei ist, indem sie kurz testweise registriert wird.
        /// Eigene, gerade aktive Hotkeys melden hier ebenfalls „belegt“ – das prüft der Aufrufer vorher.
        /// </summary>
        public bool IsFree(HotkeyBinding binding)
        {
            if (binding == null || binding.IsEmpty) return true;
            const int testId = 0xBFFF;
            bool ok = Native.RegisterHotKey(_source.Handle, testId, binding.Modifiers | Native.MOD_NOREPEAT, binding.Key);
            if (ok) Native.UnregisterHotKey(_source.Handle, testId);
            return ok;
        }

        /// <summary>Ist in Windows „Druck-Taste öffnet Bildschirmausschnitt“ aktiv?</summary>
        public static bool PrintScreenUsedBySnippingTool()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
                var v = key?.GetValue("PrintScreenKeyForSnippingEnabled");
                // Bei Windows 11 ist der Standard „an“, auch wenn der Wert fehlt
                return v == null || Convert.ToInt32(v) == 1;
            }
            catch { return false; }
        }

        public void Dispose()
        {
            UnregisterAll();
            _source.Dispose();
        }
    }
}
