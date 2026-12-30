using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Glut.Core
{
    /// <summary>Eigene Dateinamen mit Platzhaltern für Datum, Uhrzeit und fortlaufende Nummer.</summary>
    public static class FileNames
    {
        private const string DefaultDe = "Glut_{datum}_{zeit}", DefaultEn = "Glut_{date}_{time}";
        private const int MaxLength = 120;

        /// <summary>Vorgabe in der Sprache der Oberfläche, so wie sie im Eingabefeld steht.</summary>
        public static string Default => Lang.T(DefaultDe, DefaultEn);

        /// <summary>Eingabe für die Einstellungen: leer = Vorgabe, damit sie beim Sprachwechsel mitgeht.</summary>
        public static string ToSetting(string typed)
        {
            typed = (typed ?? "").Trim();
            return typed == DefaultDe || typed == DefaultEn ? "" : typed;
        }

        private static readonly Regex Marks = new(@"\{(datum|date|zeit|time|nr|no)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Reserved = new(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Dateiname samt Endung.</summary>
        /// <param name="taken">Ist dieser Name vergeben? Danach richtet sich die fortlaufende Nummer.</param>
        public static string Build(string pattern, DateTime at, string format, Func<string, bool> taken = null)
        {
            if (string.IsNullOrWhiteSpace(pattern)) pattern = DefaultDe;
            format = ImageFiles.Clean(format);
            string Fill(int number) => Safe(Marks.Replace(pattern, m => m.Groups[1].Value.ToLowerInvariant() switch
            {
                "datum" or "date" => at.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                "zeit" or "time" => at.ToString("HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture),
                _ => number.ToString("000")
            })) + "." + format;

            var name = Fill(1);
            if (taken == null || Fill(2) == name) return name; // ohne Nummer im Namen kümmert sich FreePath um doppelte
            for (int i = 2; i < 100_000 && taken(name); i++) name = Fill(i);
            return name;
        }

        /// <summary>Dateiname nach den Einstellungen, mit der nächsten freien Nummer im Speicherordner.</summary>
        public static string For(AppSettings s, DateTime at) => Build(s.FileNamePattern, at, s.Format, name => File.Exists(Path.Combine(s.SaveFolder, name)));

        /// <summary>Titelvorschlag für eine Anleitung: die häufigsten Programme und der Zeitpunkt, damit jede einen eigenen Namen hat.</summary>
        public static string GuideTitle(IEnumerable<string> apps, DateTime at)
        {
            var names = string.Join(", ", apps.Where(a => !string.IsNullOrWhiteSpace(a)).GroupBy(a => a).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key.Length > 30 ? g.Key[..30].Trim() : g.Key));
            if (names.Length > 0) names += " ";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return Lang.T($"Anleitung {names}vom {at.ToString("dd.MM.yyyy, HH:mm", inv)}", $"Guide {names}{at.ToString("yyyy-MM-dd, HH:mm", inv)}");
        }

        /// <summary>Dateiname ohne Endung für eine Anleitung, den es im Ordner weder als PDF noch als HTML gibt.</summary>
        public static string ForGuide(string folder, string title)
        {
            string name = Safe(title), free = name;
            for (int i = 2; new[] { ".pdf", ".html" }.Any(e => File.Exists(Path.Combine(folder, free + e))); i++) free = $"{name}_{i}";
            return free;
        }

        /// <summary>Ersetzt, was Windows in Dateinamen nicht erlaubt. Ordner lassen sich so auch nicht angeben.</summary>
        private static string Safe(string name)
        {
            var bad = Path.GetInvalidFileNameChars();
            name = new string(name.Select(c => bad.Contains(c) ? '-' : c).ToArray());
            if (name.Length > MaxLength) name = name[..MaxLength];
            name = name.Trim().TrimEnd('.', ' ');
            if (name.Length == 0) name = "Glut";
            return Reserved.IsMatch(name) ? "_" + name : name;
        }
    }
}
