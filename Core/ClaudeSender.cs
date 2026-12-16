using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>
    /// Legt Bilder und Text in die Zwischenablage, ohne dass sie im Windows-Verlauf (Win+V)
    /// oder in der Cloud-Zwischenablage landen. Es entsteht keine Datei auf der Festplatte.
    /// </summary>
    public static class PrivateClipboard
    {
        private static void MarkPrivate(DataObject data)
        {
            // Offizielle Formate, mit denen Windows Inhalte aus Verlauf und Cloud-Sync heraushält
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0 }));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        }

        public static void SetImage(BitmapSource image, bool @private)
        {
            var data = new DataObject();
            data.SetImage(image);
            data.SetData("PNG", new MemoryStream(Img.Encode(image, "png"))); // Browser/Electron lesen bevorzugt PNG
            if (@private) MarkPrivate(data);
            Retry(() => Clipboard.SetDataObject(data, true));
        }

        public static void SetText(string text, bool @private)
        {
            var data = new DataObject();
            data.SetText(text, TextDataFormat.UnicodeText);
            if (@private) MarkPrivate(data);
            Retry(() => Clipboard.SetDataObject(data, true));
        }

        /// <summary>Merkt sich den bisherigen Inhalt (Text, Bild oder Dateien), um ihn später zurückzulegen.</summary>
        public static Action Snapshot()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    var t = Clipboard.GetText();
                    return () => Retry(() => Clipboard.SetText(t));
                }
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    img?.Freeze();
                    return img == null ? null : () => Retry(() => Clipboard.SetImage(img));
                }
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList();
                    var copy = new StringCollection();
                    foreach (var f in files) copy.Add(f);
                    return () => Retry(() => Clipboard.SetFileDropList(copy));
                }
            }
            catch { }
            return null;
        }

        /// <summary>Die Zwischenablage ist manchmal kurz von anderen Programmen gesperrt.</summary>
        public static void Retry(Action a)
        {
            for (int i = 0; i < 10; i++)
            {
                try { a(); return; }
                catch (COMException) { System.Threading.Thread.Sleep(50); }
            }
            a();
        }
    }

    public enum SendResult { Pasted, ClaudeNotFound, CouldNotFocus }

    /// <summary>Bringt einen Screenshot (und optional einen Begleittext) direkt ins Eingabefeld der Claude-Desktop-App.</summary>
    public static class ClaudeSender
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

        public static IntPtr FindClaudeWindow()
        {
            var pids = new HashSet<uint>(Process.GetProcessesByName("claude").Select(p => (uint)p.Id));
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr best = IntPtr.Zero, hidden = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                Native.GetWindowThreadProcessId(h, out var pid);
                if (!pids.Contains(pid) || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                var sb = new StringBuilder(256);
                Native.GetWindowText(h, sb, 256);
                if (sb.Length == 0) return true;
                if (Native.IsWindowVisible(h)) { best = h; return false; }
                if (hidden == IntPtr.Zero && sb.ToString().Contains("Claude")) hidden = h;
                return true;
            }, IntPtr.Zero);
            return best != IntPtr.Zero ? best : hidden;
        }

        /// <summary>Holt ein Fenster zuverlässig nach vorn (Windows erlaubt das nicht jedem Programm).</summary>
        public static bool Activate(IntPtr hwnd)
        {
            if (Native.IsIconic(hwnd) || !Native.IsWindowVisible(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);

            var fg = Native.GetForegroundWindow();
            uint fgThread = Native.GetWindowThreadProcessId(fg, out _);
            uint cur = Native.GetCurrentThreadId();
            bool attached = fgThread != cur && Native.AttachThreadInput(cur, fgThread, true);
            Native.BringWindowToTop(hwnd);
            Native.SetForegroundWindow(hwnd);
            if (attached) Native.AttachThreadInput(cur, fgThread, false);

            if (Native.GetForegroundWindow() != hwnd)
            {
                // Rückfall: ein simulierter Tastendruck (F24, wird praktisch nie benutzt) gibt Glut
                // aus Sicht von Windows die „letzte Eingabe“ und damit das Recht zum Fensterwechsel.
                // Bewusst nicht Alt: das würde in Claude die Menüleiste aktivieren.
                Native.SendKeys((0x87, false), (0x87, true));
                Native.SetForegroundWindow(hwnd);
            }
            return Native.GetForegroundWindow() == hwnd;
        }

        /// <summary>Wartet, bis der Nutzer alle Modifikatortasten losgelassen hat (sonst würde aus Strg+V z. B. Strg+Umschalt+V).</summary>
        private static async Task WaitForModifiersReleased()
        {
            int[] keys = { 0x10, 0x11, 0x12, 0x5B, 0x5C }; // Umschalt, Strg, Alt, Win links/rechts
            for (int i = 0; i < 60 && keys.Any(k => (Native.GetAsyncKeyState(k) & 0x8000) != 0); i++)
                await Task.Delay(50);
        }

        private static void Paste() =>
            Native.SendKeys((Native.VK_CONTROL, false), (Native.VK_V, false), (Native.VK_V, true), (Native.VK_CONTROL, true));

        public static async Task<SendResult> SendAsync(BitmapSource image, string promptText, AppSettings settings)
        {
            var restore = settings.RestoreClipboard ? PrivateClipboard.Snapshot() : null;
            PrivateClipboard.SetImage(image, true);

            var hwnd = FindClaudeWindow();
            if (hwnd == IntPtr.Zero) return SendResult.ClaudeNotFound; // Bild bleibt in der Zwischenablage

            await WaitForModifiersReleased();
            if (!Activate(hwnd)) return SendResult.CouldNotFocus;
            await Task.Delay(250); // Claude braucht einen Moment, bis das Eingabefeld den Fokus hat

            Paste();
            await Task.Delay(500);

            if (!string.IsNullOrWhiteSpace(promptText))
            {
                PrivateClipboard.SetText(promptText, true);
                Paste();
                await Task.Delay(400);
            }

            if (restore != null)
            {
                try { restore(); } catch { }
            }
            return SendResult.Pasted;
        }
    }
}
