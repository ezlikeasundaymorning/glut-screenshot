using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Glut.Core
{
    /// <summary>
    /// Erkennt, ob ein Browserfenster gerade eine bestimmte KI zeigt. Der Tab-Titel allein reicht nicht
    /// (auch ein Artikel über Claude heißt „Claude …“), deshalb zählt die Domain in der Adresszeile.
    /// Die Adresse wird nur verglichen, nicht gespeichert oder protokolliert.
    /// </summary>
    internal static class BrowserTabs
    {
        /// <summary>Inhalt der Adresszeile oder null, wenn sie nicht lesbar ist (z. B. als App installierte Webseite).</summary>
        public static string ReadAddress(IntPtr hwnd)
        {
            try
            {
                var cache = new CacheRequest { TreeScope = TreeScope.Element };
                cache.Add(AutomationElement.ControlTypeProperty);
                using (cache.Activate())
                {
                    // Ebene für Ebene durch die Bedienelemente; Webseiten selbst (Document) bleiben außen vor
                    var level = new List<AutomationElement> { AutomationElement.FromHandle(hwnd) };
                    var clock = Stopwatch.StartNew();
                    for (int depth = 0; depth < 16 && level.Count > 0; depth++)
                    {
                        var next = new List<AutomationElement>();
                        foreach (var parent in level)
                        {
                            if (clock.ElapsedMilliseconds > 900) return null;
                            foreach (AutomationElement child in parent.FindAll(TreeScope.Children, Condition.TrueCondition))
                            {
                                var type = child.Cached.ControlType;
                                if (type == ControlType.Edit && child.TryGetCurrentPattern(ValuePattern.Pattern, out var p)
                                    && ParseAddress(((ValuePattern)p).Current.Value) != null)
                                    return ((ValuePattern)p).Current.Value;
                                if (type != ControlType.Document && type != ControlType.TabItem && type != ControlType.Edit) next.Add(child);
                            }
                        }
                        level = next;
                    }
                }
            }
            catch (Exception) { /* Fenster gerade geschlossen oder Browser gibt nichts preis → Titel entscheidet */ }
            return null;
        }

        /// <summary>Browser zeigen die Adresse meist ohne „https://“. Suchbegriffe und interne Seiten ergeben null.</summary>
        internal static Uri ParseAddress(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = new string(text.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim();
            if (text.Any(char.IsWhiteSpace)) return null;
            if (!text.Contains("://")) text = "https://" + text;
            return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.Host.Contains('.') ? uri : null;
        }

        /// <summary>Gehört die Adresse zu dieser Seite? <paramref name="site"/> ist eine Domain, wahlweise mit Pfad („x.com/i/grok“).</summary>
        internal static bool AddressMatches(Uri address, string site)
        {
            int slash = site.IndexOf('/');
            string host = slash < 0 ? site : site[..slash], path = slash < 0 ? "" : site[slash..];
            bool sameHost = address.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || address.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);
            return sameHost && (path == "" || address.AbsolutePath.Equals(path, StringComparison.OrdinalIgnoreCase) || address.AbsolutePath.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Nur wenn die Adresse nicht lesbar ist: das Stichwort muss ein eigener Teil des Titels sein, nicht nur darin vorkommen.</summary>
        internal static bool TitleMatches(string title, string keyword) =>
            Regex.Split(title, @"\s+[-–—|·]\s+").Any(part => Regex.IsMatch(part.Trim(), $@"^{Regex.Escape(keyword)}(\s+(und|and)\s+\d+\s.*)?$", RegexOptions.IgnoreCase));

        internal static bool Shows(AiTarget target, string title, string address)
        {
            // Beim eigenen Ziel hat der Nutzer das Stichwort selbst gewählt
            if (target.Id == AiTargets.CustomId && target.Titles.Any(k => title.Contains(k, StringComparison.OrdinalIgnoreCase))) return true;
            if (ParseAddress(address) is { } uri) return target.Sites.Any(s => AddressMatches(uri, s));
            return target.Id != AiTargets.CustomId && target.Titles.Any(k => TitleMatches(title, k));
        }
    }
}
