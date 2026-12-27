using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Glut.Core
{
    /// <summary>Verknüpfung im Startmenü des Nutzers (ohne Adminrechte). Nur auf Wunsch, Glut legt sie nie von selbst an.</summary>
    public static class StartMenu
    {
        private static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Glut.lnk");

        public static bool IsEnabled(string link = null) =>
            string.Equals(Target(link ?? DefaultPath), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

        public static void Set(bool enabled, string link = null)
        {
            link ??= DefaultPath;
            if (enabled == IsEnabled(link)) return;
            // Ausgeschaltet wird nur die eigene Verknüpfung; eine auf ein anderes Glut bleibt (IsEnabled ist dann schon false)
            if (!enabled) { File.Delete(link); return; }

            var shell = (IShellLinkW)new ShellLink();
            try
            {
                shell.SetPath(Environment.ProcessPath);
                shell.SetWorkingDirectory(Path.GetDirectoryName(Environment.ProcessPath));
                shell.SetDescription("Glut – Screenshots");
                Directory.CreateDirectory(Path.GetDirectoryName(link));
                ((IPersistFile)shell).Save(link, true);
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        /// <summary>Ziel der Verknüpfung oder null, wenn es sie nicht gibt oder sie unlesbar ist.</summary>
        internal static string Target(string link)
        {
            if (!File.Exists(link)) return null;
            var shell = (IShellLinkW)new ShellLink();
            try
            {
                ((IPersistFile)shell).Load(link, 0);
                var path = new StringBuilder(1024);
                shell.GetPath(path, path.Capacity, IntPtr.Zero, 0);
                return path.ToString();
            }
            catch (Exception ex) { Log.Error("Startmenü lesen", ex); return null; }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        // Die Reihenfolge der Methoden ist durch Windows vorgegeben
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);
            void GetIDList(out IntPtr idList);
            void SetIDList(IntPtr idList);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int icon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
