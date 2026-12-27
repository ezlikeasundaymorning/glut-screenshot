using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>
    /// Aufnahme des aktiven Fensters.
    /// Merkt sich das zuletzt aktive fremde Fenster, damit auch der Aufruf über das Tray-Menü
    /// (bei dem kurz Glut bzw. die Taskleiste aktiv ist) das richtige Fenster trifft.
    /// </summary>
    public sealed class WindowCapture : IDisposable
    {
        private static readonly uint OwnPid = (uint)Environment.ProcessId;
        private readonly Native.WinEventProc _proc; // Referenz halten, sonst räumt der GC den Callback weg
        private readonly IntPtr _hook;
        private IntPtr _lastForeign;

        public WindowCapture()
        {
            _proc = (_, _, hwnd, _, _, _, _) => { if (IsCapturable(hwnd)) _lastForeign = Root(hwnd); };
            _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _proc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            var fg = Native.GetForegroundWindow();
            if (IsCapturable(fg)) _lastForeign = Root(fg);
        }

        public void Dispose()
        {
            if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
        }

        /// <summary>Das Fenster, das aufgenommen werden soll, oder IntPtr.Zero.</summary>
        public IntPtr Target()
        {
            var fg = Native.GetForegroundWindow();
            if (IsCapturable(fg)) return Root(fg);
            return _lastForeign != IntPtr.Zero && IsCapturable(_lastForeign) ? _lastForeign : IntPtr.Zero;
        }

        private static IntPtr Root(IntPtr hwnd)
        {
            var root = Native.GetAncestor(hwnd, Native.GA_ROOT);
            return root == IntPtr.Zero ? hwnd : root;
        }

        /// <summary>Fremdes, sichtbares, nicht minimiertes Fenster – nicht Desktop, Taskleiste oder Glut selbst.</summary>
        public static bool IsCapturable(IntPtr hwnd, bool includeOwn = false)
        {
            if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return false;
            hwnd = Root(hwnd);
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return false;
            // Von Windows versteckte („cloaked“) Fenster, z. B. Store-Apps im Hintergrund oder auf anderen Desktops
            if (Native.DwmGetWindowAttributeInt(hwnd, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
            // Winzige Hilfsfenster
            var b = ScreenCapture.WindowBounds(hwnd);
            if (b == null || b.Value.Width < 20 || b.Value.Height < 20) return false;
            Native.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == OwnPid && !includeOwn) return false;
            var cls = new StringBuilder(64);
            Native.GetClassName(hwnd, cls, cls.Capacity);
            switch (cls.ToString())
            {
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": case "Progman": case "WorkerW":
                case "NotifyIconOverflowWindow": case "TopLevelWindowForOverflowXamlIsland":
                case "Windows.UI.Core.CoreWindow": case "XamlExplorerHostIslandWindow":
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Sichtbare Fenster von vorn nach hinten, als Rechtecke relativ zur linken oberen Ecke der Aufnahme
        /// und auf sie begrenzt. Durchklickbare Überlagerungen (z. B. von Grafiktreibern) zählen nicht.
        /// </summary>
        public static List<Int32Rect> VisibleWindows(int left, int top, int width, int height)
        {
            var list = new List<Int32Rect>();
            Native.EnumWindows((hwnd, _) =>
            {
                if (!IsCapturable(hwnd, includeOwn: true)) return true;
                int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TRANSPARENT) != 0) return true;
                if ((ex & Native.WS_EX_LAYERED) != 0 && Native.GetWindowTextLength(hwnd) == 0) return true;
                var b = ScreenCapture.WindowBounds(hwnd).Value;
                int x0 = Math.Max(0, b.X - left), y0 = Math.Max(0, b.Y - top);
                int x1 = Math.Min(width, b.X - left + b.Width), y1 = Math.Min(height, b.Y - top + b.Height);
                if (x1 - x0 >= 20 && y1 - y0 >= 20) list.Add(new Int32Rect(x0, y0, x1 - x0, y1 - y0));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>
        /// Nimmt das Fenster so auf, wie es auf dem Bildschirm zu sehen ist: sichtbarer Rahmen ohne
        /// unsichtbaren Schattenrand, begrenzt auf den Bildschirm (maximierte Fenster ragen sonst darüber hinaus).
        /// </summary>
        public static BitmapSource Capture(IntPtr hwnd)
        {
            var vis = ScreenCapture.WindowBounds(hwnd);
            if (vis == null) return null;
            var v = vis.Value;
            int sx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), sy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
            int sw = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), sh = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
            int left = Math.Max(v.X, sx), top = Math.Max(v.Y, sy);
            int right = Math.Min(v.X + v.Width, sx + sw), bottom = Math.Min(v.Y + v.Height, sy + sh);
            if (right - left < 2 || bottom - top < 2) return null;
            return ScreenCapture.CaptureRect(left, top, right - left, bottom - top);
        }
    }
}
