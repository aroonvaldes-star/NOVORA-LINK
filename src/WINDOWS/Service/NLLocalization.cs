using System.Globalization;

namespace NOVORA.Localization;

/// <summary>
/// Soporte bilingüe compartido (Español / English) para Windows, Linux y LINK Control (Android).
/// </summary>
public static class NLLocalization
{
    private static string _currentLanguage = DetectDefaultLanguage();

    public static event EventHandler? LanguageChanged;

    public static string CurrentLanguage => _currentLanguage;

    public static bool IsEnglish => string.Equals(_currentLanguage, "en", StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? language) =>
        string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";

    public static void SetLanguage(string? language)
    {
        string normalized = Normalize(language);
        if (string.Equals(_currentLanguage, normalized, StringComparison.Ordinal))
            return;
        _currentLanguage = normalized;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string T(string es, string en) => IsEnglish ? en : es;

    private static string DetectDefaultLanguage()
    {
        string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return string.Equals(iso, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
    }
}
