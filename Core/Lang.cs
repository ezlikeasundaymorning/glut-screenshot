using System;
using System.Globalization;
using System.Windows.Markup;

namespace Glut.Core
{
    /// <summary>
    /// Sprache der Oberfläche. Beide Fassungen stehen direkt nebeneinander im Code: Lang.T("deutsch", "english"),
    /// in XAML {c:Tr 'deutsch', 'english'}.
    /// </summary>
    public static class Lang
    {
        public const string Auto = "auto", De = "de", En = "en";

        public static bool IsEnglish { get; private set; } = Resolve(Auto);

        public static string T(string de, string en) => IsEnglish ? en : de;

        public static void Set(string setting) => IsEnglish = Resolve(setting);

        /// <summary>„auto“ richtet sich nach Windows: Deutsch bleibt Deutsch, alles andere wird Englisch.</summary>
        public static bool Resolve(string setting) => setting switch
        {
            De => false,
            En => true,
            _ => !IsGerman(CultureInfo.CurrentUICulture)
        };

        internal static bool IsGerman(CultureInfo culture) => culture.TwoLetterISOLanguageName == "de";

        /// <summary>Anzeigename für die Art eines sensiblen Fundes.</summary>
        public static string Kind(string kind) => kind switch
        {
            "E-Mail" => T(kind, "email"),
            "API-Schlüssel" => T(kind, "API key"),
            "Telefon" => T(kind, "phone number"),
            "Kartennummer" => T(kind, "card number"),
            "Token" => T(kind, "token"),
            Ocr.Credentials => T(kind, "credentials"),
            Ocr.PrivateKey => T("privater Schlüssel", "private key"),
            Ocr.CustomTerm => T("eigener Begriff", "custom term"),
            _ => kind
        };
    }

    /// <summary>Zweisprachiger Text in XAML; wird beim Öffnen des Fensters ausgewertet.</summary>
    public class TrExtension : MarkupExtension
    {
        private readonly string _de, _en;
        public TrExtension(string de, string en) { _de = de; _en = en; }
        public override object ProvideValue(IServiceProvider serviceProvider) => Lang.T(_de, _en);
    }
}