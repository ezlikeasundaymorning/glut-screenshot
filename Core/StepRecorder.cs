using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Glut.Core
{
    /// <summary>Ein Mausklick in physischen Bildschirmpixeln.</summary>
    internal readonly record struct ClickInfo(int X, int Y, bool Right, uint Time);

    /// <summary>
    /// Meldet Mausklicks in allen Programmen, solange der Schritt-Rekorder läuft. Es ist ein reiner Maus-Hook:
    /// Tasteneingaben sieht Glut nicht. Eigener Thread, damit die Maus nie auf die Oberfläche warten muss.
    /// </summary>
    internal sealed class ClickWatcher : IDisposable
    {
        private readonly Action<ClickInfo> _clicked;
        private readonly Native.HookProc _proc; // Referenz halten, sonst räumt der GC den Callback weg
        private readonly Dispatcher _dispatcher;
        private IntPtr _hook;

        public bool IsActive => _hook != IntPtr.Zero;

        public ClickWatcher(Action<ClickInfo> clicked)
        {
            _clicked = clicked;
            _proc = OnMouse;
            Dispatcher dispatcher = null;
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _proc, Native.GetModuleHandle(null), 0);
                ready.Set();
                Dispatcher.Run();
                if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }) { IsBackground = true, Name = "Glut Klicks" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();
            _dispatcher = dispatcher;
        }

        private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && (int)message is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN)
            {
                try
                {
                    var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(data);
                    _clicked(new ClickInfo(m.pt.X, m.pt.Y, (int)message == Native.WM_RBUTTONDOWN, m.time));
                }
                catch (Exception ex) { Log.Error("Klick aufnehmen", ex); }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, message, data); // der Klick geht immer weiter
        }

        public void Dispose() => _dispatcher.InvokeShutdown();
    }

    /// <summary>Was angeklickt wurde, für die vorgeschlagene Beschreibung.</summary>
    internal sealed record ClickTarget(string App, string Name = "", bool Field = false)
    {
        public string Sentence(bool right, bool twice)
        {
            string de = twice ? "Doppelklick" : right ? "Rechtsklick" : "Klick", en = twice ? "Double-click" : right ? "Right-click" : "Click";
            string inApp = App.Length > 0 && App != Name ? $" ({App})" : "";
            if (Field && Name.Length > 0) return Lang.T($"{de} in das Feld „{Name}“{inApp}", $"{en} the field “{Name}”{inApp}");
            if (Field) return Lang.T($"{de} in ein Eingabefeld{inApp}", $"{en} an input field{inApp}");
            if (Name.Length > 0) return Lang.T($"{de} auf „{Name}“{inApp}", $"{en} “{Name}”{inApp}");
            return App.Length > 0 ? Lang.T($"{de} in {App}", $"{en} in {App}") : Lang.T($"{de} auf die markierte Stelle", $"{en} the marked spot");
        }

        // Nur Bedienelemente mit einer festen Beschriftung. Inhalte von Textfeldern und Dokumenten werden nie gelesen.
        private static readonly ControlType[] Named =
        {
            ControlType.Button, ControlType.SplitButton, ControlType.MenuItem, ControlType.TabItem, ControlType.ListItem, ControlType.TreeItem,
            ControlType.CheckBox, ControlType.RadioButton, ControlType.ComboBox, ControlType.Hyperlink, ControlType.HeaderItem
        };

        /// <summary>Fragt Windows nach dem Bedienelement an dieser Stelle. Kann hängen, wenn das andere Programm nicht antwortet.</summary>
        public static ClickTarget At(int x, int y, IntPtr root)
        {
            var app = AppName(root);
            try
            {
                var el = AutomationElement.FromPoint(new Point(x, y));
                string label = "";
                // Im Knopf liegt oft noch ein Bild oder Text: ein paar Ebenen nach oben schauen
                for (int i = 0; i < 4 && el != null; i++)
                {
                    var now = el.Current;
                    if (now.ControlType == ControlType.Window) break;
                    if (now.ControlType == ControlType.Edit) return new ClickTarget(app, now.IsPassword ? "" : Clean(now.Name), Field: true);
                    var name = Clean(now.Name);
                    if (name.Length > 0 && Named.Contains(now.ControlType)) return new ClickTarget(app, name);
                    if (label.Length == 0 && now.ControlType == ControlType.Text) label = name;
                    el = TreeWalker.ControlViewWalker.GetParent(el);
                }
                return new ClickTarget(app, label);
            }
            catch (Exception) { return new ClickTarget(app); } // Element schon weg oder das Programm gibt nichts preis
        }

        internal static string Clean(string name)
        {
            name = Regex.Replace(name ?? "", @"[\s\p{C}]+", " ").Trim();
            return name.Length > 60 ? name[..59].TrimEnd() + "…" : name;
        }

        private static string AppName(IntPtr root)
        {
            switch (StepRecorder.ClassOf(root))
            {
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": return Lang.T("Taskleiste", "taskbar");
                case "Progman": case "WorkerW": return "Desktop";
            }
            try
            {
                Native.GetWindowThreadProcessId(root, out var pid);
                using var p = Process.GetProcessById((int)pid);
                if (p.ProcessName == "ApplicationFrameHost") // Store-Apps stecken in einem Rahmen von Windows
                {
                    var title = new StringBuilder(256);
                    Native.GetWindowText(root, title, title.Capacity);
                    return Clean(title.ToString());
                }
                try
                {
                    var d = Clean(p.MainModule?.FileVersionInfo.FileDescription);
                    if (d.Length > 0) return d;
                }
                catch (Exception) { /* fremdes Programm mit höheren Rechten → Prozessname */ }
                return Clean(p.ProcessName);
            }
            catch (Exception) { return ""; }
        }
    }

    /// <summary>
    /// Nimmt bei jedem Klick das angeklickte Fenster auf, noch bevor der Klick dort ankommt.
    /// Die Schritte liegen nur im Arbeitsspeicher und nicht im Verlauf, Claude kann sie also nicht abrufen.
    /// </summary>
    internal sealed class StepRecorder : IDisposable
    {
        public const int MaxSteps = 100;
        /// <summary>So lange darf ein Klick höchstens auf die Aufnahme warten. Windows schaltet zu langsame Hooks ab.</summary>
        private const int MaxDelay = 180;

        private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
        private readonly List<Task> _pending = new();
        private readonly bool _includeOwn;
        private ClickWatcher _watcher;
        private volatile bool _paused;
        private int _started; // begonnene Schritte, zählt vor der Oberfläche

        // Für Doppelklicks: der vorige Klick (nur im Klick-Thread)
        private ClickInfo _last;
        private Recorded _lastStep;

        private sealed class Recorded
        {
            public GuideStep Step = new();
            public ClickTarget Target = new("");
            public bool Right, Twice;
            public void Describe() => (Step.Text, Step.App) = (Target.Sentence(Right, Twice), Target.App);
        }

        /// <summary>Nur im UI-Thread lesen und ändern.</summary>
        public List<GuideStep> Steps { get; } = new();
        public event Action Changed;

        /// <param name="includeOwn">Für den Selbsttest: auch Klicks auf Fenster von Glut zählen.</param>
        public StepRecorder(bool includeOwn = false) => _includeOwn = includeOwn;

        public bool Paused { get => _paused; set => _paused = value; }
        public bool IsFull => Steps.Count >= MaxSteps;

        public void Start()
        {
            _watcher = new ClickWatcher(OnClick);
            if (!_watcher.IsActive) throw new InvalidOperationException(Lang.T("Windows erlaubt gerade keine Klick-Aufnahme.", "Windows does not allow recording clicks right now."));
        }

        internal static string ClassOf(IntPtr hwnd)
        {
            var cls = new StringBuilder(64);
            Native.GetClassName(hwnd, cls, cls.Capacity);
            return cls.ToString();
        }

        /// <summary>Läuft im Klick-Thread und hält den Klick kurz auf, damit das Bild den Zustand davor zeigt.</summary>
        internal void OnClick(ClickInfo c)
        {
            if (_paused) return;
            var hit = Native.WindowFromPoint(new Native.POINT { X = c.X, Y = c.Y });
            var root = Native.GetAncestor(hit, Native.GA_ROOT);
            if (root == IntPtr.Zero) root = hit;
            Native.GetWindowThreadProcessId(root, out var pid);
            if (pid == Environment.ProcessId && !_includeOwn) { _lastStep = null; return; } // eigenes Bedienfeld

            if (_lastStep is { } previous && !c.Right && !_last.Right && c.Time - _last.Time <= Native.GetDoubleClickTime()
                && Math.Abs(c.X - _last.X) <= 6 && Math.Abs(c.Y - _last.Y) <= 6)
            {
                _last = c;
                _ui.BeginInvoke(() => { previous.Twice = true; previous.Describe(); Changed?.Invoke(); });
                return;
            }
            if (_started >= MaxSteps) return;
            _started++;

            var area = AreaFor(root, c.X, c.Y);
            var shot = Task.Run(() => ScreenCapture.CaptureRect(area.X, area.Y, area.Width, area.Height));
            var target = Task.Run(() => ClickTarget.At(c.X, c.Y, root));
            var item = new Recorded { Right = c.Right };
            item.Step.Click = new Point(c.X - area.X, c.Y - area.Y);
            item.Describe();
            _last = c;
            _lastStep = item;
            _ui.BeginInvoke(() =>
            {
                Steps.Add(item.Step);
                _pending.Add(Complete(item, shot, target));
                Changed?.Invoke();
            });
            try { Task.WaitAll(new Task[] { shot, target }, MaxDelay); }
            catch (AggregateException) { /* Complete meldet den Fehler */ }
        }

        private async Task Complete(Recorded item, Task<BitmapSource> shot, Task<ClickTarget> target)
        {
            try
            {
                var image = await shot;
                item.Step.Png = await Task.Run(() => Img.Encode(image, "png"));
                if (await Task.WhenAny(target, Task.Delay(1500)) == target) item.Target = await target;
                item.Describe();
            }
            catch (Exception ex)
            {
                Log.Error("Schritt aufnehmen", ex);
                Remove(item.Step);
            }
            Changed?.Invoke();
        }

        private void Remove(GuideStep step)
        {
            if (Steps.Remove(step)) Interlocked.Decrement(ref _started);
        }

        public void RemoveLast()
        {
            if (Steps.Count > 0) Remove(Steps[^1]);
            Changed?.Invoke();
        }

        /// <summary>Hört auf und wartet, bis alle Bilder fertig sind.</summary>
        public async Task<List<GuideStep>> StopAsync()
        {
            _paused = true;
            Dispose();
            await _ui.InvokeAsync(() => { }, DispatcherPriority.Background); // Klicks, die schon unterwegs sind
            await Task.WhenAll(_pending);
            return Steps;
        }

        public void Dispose()
        {
            _watcher?.Dispose();
            _watcher = null;
        }

        /// <summary>Das angeklickte Fenster. Menüs und kleine Fenster zusammen mit dem Programm dahinter, Taskleiste und Startmenü mit dem ganzen Monitor.</summary>
        private Int32Rect AreaFor(IntPtr root, int x, int y)
        {
            var mon = ScreenCapture.MonitorAt(x, y);
            if (!WindowCapture.IsCapturable(root, _includeOwn) || ScreenCapture.WindowBounds(root) is not { } b) return mon;
            if (b.Width < 400 || b.Height < 250)
            {
                var front = Native.GetForegroundWindow();
                if (!WindowCapture.IsCapturable(front, _includeOwn) || ScreenCapture.WindowBounds(Native.GetAncestor(front, Native.GA_ROOT)) is not { } f) return mon;
                b = Union(b, f);
            }
            return Within(b, mon, x, y);
        }

        private static Int32Rect Union(Int32Rect a, Int32Rect b)
        {
            int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new Int32Rect(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
        }

        /// <summary>Auf den Monitor begrenzt. Läge der Klick außerhalb, ist es der ganze Monitor.</summary>
        internal static Int32Rect Within(Int32Rect r, Int32Rect mon, int x, int y)
        {
            int x0 = Math.Max(r.X, mon.X), y0 = Math.Max(r.Y, mon.Y);
            int x1 = Math.Min(r.X + r.Width, mon.X + mon.Width), y1 = Math.Min(r.Y + r.Height, mon.Y + mon.Height);
            return x < x0 || y < y0 || x >= x1 || y >= y1 ? mon : new Int32Rect(x0, y0, x1 - x0, y1 - y0);
        }
    }
}
