using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace Glut.Core
{
    /// <summary>
    /// Fehlerprotokoll in %APPDATA%\Glut\fehler.log. Nur lokal, es wird nichts verschickt.
    /// Enthält Zeit, Version und technische Fehlermeldung, nie Bilder oder erkannten Text.
    /// </summary>
    public static class Log
    {
        private const long MaxBytes = 200_000;
        private static readonly object Gate = new();
        private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);

        /// <summary>Nur für den Selbsttest: anderer Ordner, damit das echte Protokoll unberührt bleibt.</summary>
        internal static string FolderOverride;

        public static string FilePath => Path.Combine(FolderOverride ?? AppSettings.Folder, "fehler.log");

        public static void Error(string where, Exception ex)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    // Eine alte Datei reicht: das Protokoll wächst nie über rund 400 KB
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxBytes)
                        File.Move(FilePath, FilePath + ".alt", overwrite: true);
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  Glut {Version}  {where}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}", Encoding.UTF8);
                }
            }
            catch { /* Protokollieren darf nie selbst zum Fehler werden */ }
        }
    }
}
