using System;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

namespace Glut.Core
{
    /// <summary>
    /// Fragt GitHub nach der neuesten Version. Es wird nur die Weiterleitung der öffentlichen Release-Seite gelesen:
    /// kein Konto, keine Kennung, kein Download (GitHub sieht wie bei jedem Aufruf die IP-Adresse). Automatisch nur, wenn der Nutzer es eingeschaltet hat.
    /// </summary>
    public static class UpdateCheck
    {
        public const string LatestUrl = "https://github.com/ezlikeasundaymorning/glut-screenshot/releases/latest";

        public static Version Current { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version);

        /// <summary>Die neueste veröffentlichte Version. Wirft bei fehlender Verbindung oder unerwarteter Antwort.</summary>
        public static async Task<Version> LatestAsync()
        {
            using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };
            using var request = new HttpRequestMessage(HttpMethod.Head, LatestUrl);
            request.Headers.UserAgent.ParseAdd("Glut");
            using var response = await http.SendAsync(request);
            return VersionFrom(response.Headers.Location)
                ?? throw new InvalidOperationException(Lang.T("GitHub hat keine Version genannt.", "GitHub did not name a version."));
        }

        /// <summary>„…/releases/tag/v1.2.3“ → 1.2.3; alles andere → null.</summary>
        internal static Version VersionFrom(Uri location)
        {
            const string marker = "/releases/tag/v";
            var text = location?.OriginalString ?? "";
            int i = text.LastIndexOf(marker, StringComparison.Ordinal);
            return i >= 0 && Version.TryParse(text[(i + marker.Length)..], out var v) ? Normalize(v) : null;
        }

        internal static bool IsNewer(Version latest, Version current) => latest != null && latest > current;

        internal static bool IsDue(DateTime? last, DateTime now) => last == null || now - last >= TimeSpan.FromHours(24) || last > now;

        private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    }
}
