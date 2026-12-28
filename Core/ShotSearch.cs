using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Glut.Core
{
    /// <summary>Vergleicht Suchwörter mit erkanntem Text und verzeiht dabei typische Lesefehler der Texterkennung.</summary>
    internal static class ShotSearch
    {
        /// <summary>Alle Wörter der Suche müssen vorkommen, egal in welcher Reihenfolge und auch als Teil eines Wortes.</summary>
        public static bool Matches(string text, string query)
        {
            var folded = Fold(text);
            return query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).All(w => folded.Contains(Fold(w), StringComparison.Ordinal));
        }

        /// <summary>Klein, ohne Akzente, und leicht verwechselte Zeichen gleich: „Bayem“ = „Bayern“, „l0“ = „10“.</summary>
        internal static string Fold(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.ToLowerInvariant(c) switch { 'l' or '1' or '|' or 'ı' => 'i', '0' => 'o', var x => x });
            }
            return sb.Replace("ß", "ss").Replace("rn", "m").ToString();
        }
    }
}