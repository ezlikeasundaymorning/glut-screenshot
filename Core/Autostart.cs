using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace Glut.Core
{
    /// <summary>Eintrag unter HKCU\…\Run: Glut startet bei der Windows-Anmeldung (ohne Adminrechte).</summary>
    public static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Glut";

        private static string ExePath => Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule.FileName;

        public static bool IsEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string v && v.Trim('"').Equals(ExePath, StringComparison.OrdinalIgnoreCase);
        }

        public static void Set(bool enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{ExePath}\"");
            else if (key.GetValue(ValueName) != null) key.DeleteValue(ValueName);
        }
    }
}
