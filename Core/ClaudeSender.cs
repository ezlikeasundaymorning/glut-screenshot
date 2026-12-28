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

        /// <summary>Ein Inhalt, den Windows weder in den Verlauf noch in die Cloud übernimmt.</summary>
        internal static DataObject Private(Action<DataObject> fill)
        {
            var data = new DataObject();
            fill(data);
            MarkPrivate(data);
            return data;
        }

        private static Action PutBack(Action<DataObject> fill) => () => Retry(() => Clipboard.SetDataObject(Private(fill), true));

        /// <summary>
        /// Merkt sich den bisherigen Inhalt (Text, Bild oder Dateien), um ihn später zurückzulegen. Immer als privat:
        /// Was in den Verlauf durfte, steht dort schon, und ein Passwort aus einem Passwortmanager darf dort nicht landen.
        /// </summary>
        public static Action Snapshot()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    var t = Clipboard.GetText();
                    return PutBack(d => d.SetText(t, TextDataFormat.UnicodeText));
                }
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    img?.Freeze();
                    return img == null ? null : PutBack(d => d.SetImage(img));
                }
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList();
                    var copy = new StringCollection();
                    foreach (var f in files) copy.Add(f);
                    return PutBack(d => d.SetFileDropList(copy));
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

    public enum SendResult { Pasted, OpenedInBrowser, NotFound, CouldNotFocus, Interrupted }

    /// <summary>
    /// Bringt einen Screenshot (und optional einen Begleittext) direkt ins Eingabefeld einer KI:
    /// Desktop-App oder offener Browser-Tab. Ist nichts offen, wird die Web-Adresse geöffnet.
    /// </summary>
    public static class ClaudeSender
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

        public static IntPtr FindClaudeWindow() => FindWindow(AiTargets.Known[0]);

        /// <summary>Wie <see cref="FindWindow"/>, aber ohne die Oberfläche aufzuhalten. Antwortet ein Browser nicht, gilt er als nicht gefunden.</summary>
        private static async Task<IntPtr> FindWindowAsync(AiTarget target)
        {
            var search = Task.Run(() => FindWindow(target));
            return await Task.WhenAny(search, Task.Delay(4000)) == search ? await search : IntPtr.Zero;
        }

        /// <summary>Fenster der Desktop-App, sonst ein Browserfenster, dessen aktiver Tab die KI zeigt.</summary>
        public static IntPtr FindWindow(AiTarget target)
        {
            var app = FindAppWindow(target.Processes);
            return app != IntPtr.Zero ? app : FindBrowserWindow(target);
        }

        private static HashSet<uint> Pids(IEnumerable<string> names)
        {
            var set = new HashSet<uint>();
            foreach (var n in names)
                foreach (var p in Process.GetProcessesByName(n)) { set.Add((uint)p.Id); p.Dispose(); }
            return set;
        }

        private static string Title(IntPtr h)
        {
            var sb = new StringBuilder(512);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private static IntPtr FindAppWindow(string[] processes)
        {
            if (processes.Length == 0) return IntPtr.Zero;
            var pids = Pids(processes);
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr best = IntPtr.Zero, hidden = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                Native.GetWindowThreadProcessId(h, out var pid);
                if (!pids.Contains(pid) || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                if (Title(h).Length == 0) return true;
                if (Native.IsWindowVisible(h)) { best = h; return false; }
                if (hidden == IntPtr.Zero) hidden = h; // z. B. ins Tray minimiert
                return true;
            }, IntPtr.Zero);
            return best != IntPtr.Zero ? best : hidden;
        }

        private static IntPtr FindBrowserWindow(AiTarget target)
        {
            if (target.Titles.Length == 0 && target.Sites.Length == 0) return IntPtr.Zero;
            var clock = Stopwatch.StartNew();
            foreach (var h in BrowserWindows())
            {
                // Nach zwei Sekunden nur noch nach dem Titel gehen, damit das Senden nicht hängt
                var address = clock.ElapsedMilliseconds < 2000 ? BrowserTabs.ReadAddress(h) : null;
                if (BrowserTabs.Shows(target, Title(h), address)) return h;
            }
            return IntPtr.Zero;
        }

        internal static List<IntPtr> BrowserWindows()
        {
            var windows = new List<IntPtr>();
            var pids = Pids(AiTargets.Browsers);
            if (pids.Count == 0) return windows;

            EnumWindows((h, _) => // Reihenfolge = Z-Reihenfolge → das zuletzt benutzte Fenster zuerst
            {
                if (!Native.IsWindowVisible(h)) return true;
                Native.GetWindowThreadProcessId(h, out var pid);
                if (pids.Contains(pid) && Title(h).Length > 0) windows.Add(h);
                return true;
            }, IntPtr.Zero);
            return windows;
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
                // Bewusst nicht Alt: das würde in vielen Apps die Menüleiste aktivieren.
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

        /// <summary>
        /// Führt die Einfüge-Schritte nacheinander aus und hört auf, sobald das Zielfenster nicht mehr vorn ist.
        /// Sonst könnte ein Screenshot in einem fremden Programm landen. Gibt die Zahl der erledigten Schritte zurück.
        /// </summary>
        internal static async Task<int> PasteAll(int steps, Func<bool> targetInFront, Func<int, Task> paste)
        {
            for (int i = 0; i < steps; i++)
            {
                if (!targetInFront()) return i;
                await paste(i);
            }
            return steps;
        }

        /// <summary>
        /// Fügt die Bilder nacheinander ein, danach den Text. Die Zwischenablage fasst nur ein Bild: Klappt das Einfügen nicht,
        /// bleibt ein einzelnes Bild dort liegen, bei mehreren bleibt sie unverändert. Ohne Bilder geht nur der Text hinüber.
        /// </summary>
        public static async Task<(SendResult Result, int Pasted)> SendAsync(IReadOnlyList<BitmapSource> images, string promptText, AppSettings settings)
        {
            var target = AiTargets.Resolve(settings);
            var restore = settings.RestoreClipboard ? PrivateClipboard.Snapshot() : null;
            bool single = images.Count == 1;
            bool textOnly = images.Count == 0;
            if (single) PrivateClipboard.SetImage(images[0], true);
            else if (textOnly) PrivateClipboard.SetText(promptText, true);

            var hwnd = await FindWindowAsync(target);
            if (hwnd == IntPtr.Zero)
            {
                // Nichts offen → Web-Adresse öffnen. Das Bild bleibt in der Zwischenablage, der Nutzer fügt es selbst ein:
                // ob die Seite schon geladen und angemeldet ist, kann Glut nicht zuverlässig erkennen.
                if (string.IsNullOrWhiteSpace(target.Url)) return (SendResult.NotFound, 0);
                try { Process.Start(new ProcessStartInfo(target.Url) { UseShellExecute = true }); }
                catch { return (SendResult.NotFound, 0); }
                return (SendResult.OpenedInBrowser, 0);
            }

            await WaitForModifiersReleased();
            if (!Activate(hwnd)) return (SendResult.CouldNotFocus, 0);
            await Task.Delay(300); // die App braucht einen Moment, bis das Eingabefeld den Fokus hat

            bool withText = !string.IsNullOrWhiteSpace(promptText);
            int steps = images.Count + (withText ? 1 : 0);
            int done = await PasteAll(steps, () => Native.GetForegroundWindow() == hwnd, async i =>
            {
                bool text = i == images.Count;
                if (text) PrivateClipboard.SetText(promptText, true);
                else if (!single) PrivateClipboard.SetImage(images[i], true);
                Paste();
                // Bei mehreren Bildern etwas länger: erst muss die App das vorige aus der Zwischenablage gelesen haben
                await Task.Delay(text ? 400 : single ? 500 : 800);
            });
            if (done == 0 && (single || textOnly)) return (SendResult.CouldNotFocus, 0); // der Inhalt bleibt in der Zwischenablage

            if (restore != null)
            {
                try { restore(); } catch { }
            }
            return (done == steps ? SendResult.Pasted : done == 0 ? SendResult.CouldNotFocus : SendResult.Interrupted, Math.Min(done, images.Count));
        }
    }
}