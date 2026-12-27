using Android.Content;
using Android.Content.Res;

namespace NOVORA.AndroidUI;

internal sealed record NLAndroidUIPalette(
    string Background, string Surface, string SurfaceRaised, string Border,
    string Text, string Muted, string Accent, string AccentText,
    string Navigation, string Disabled, string Success, string Warning, string Error,
    int CardRadius, int PagePadding, int TouchTarget);

internal static class NLAndroidUITheme
{
    private const string Preferences = "novora.android.ui";
    private const string ThemeKey = "theme";
    private const string LanguageKey = "language";

    internal static readonly NLAndroidUIPalette Dark = new(
        "#0A0E17", "#121726", "#1A2136", "#2B3754",
        "#FFFFFF", "#94A3B8", "#2443E6", "#FFFFFF",
        "#0E1320", "#94A3B8", "#2ED192", "#F2B84B", "#FF6670",
        12, 16, 48);

    internal static readonly NLAndroidUIPalette Light = new(
        "#F4F6FB", "#FFFFFF", "#EDF1F8", "#D7DDE8",
        "#121722", "#657087", "#2443E6", "#FFFFFF",
        "#FFFFFF", "#657087", "#0F6B48", "#976C00", "#B3262E",
        12, 16, 48);

    internal static bool IsDark(Context context) =>
        context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.GetString(ThemeKey, "light") == "dark";

    internal static NLAndroidUIPalette Current(Context context) => IsDark(context) ? Dark : Light;

    internal static Context ApplyTo(Context context)
    {
        var configuration = new Configuration(context.Resources!.Configuration);
        configuration.UiMode = (configuration.UiMode & ~UiMode.NightMask) |
            (IsDark(context) ? UiMode.NightYes : UiMode.NightNo);
        return context.CreateConfigurationContext(configuration) ?? context;
    }

    internal static void Toggle(Context context)
    {
        var value = IsDark(context) ? "light" : "dark";
        context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.Edit()?.PutString(ThemeKey, value)?.Apply();
    }

    internal static string GetLanguage(Context context)
    {
        string? saved = context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.GetString(LanguageKey, null);
        return string.IsNullOrWhiteSpace(saved) ? NOVORA.Localization.NLLocalization.CurrentLanguage : NOVORA.Localization.NLLocalization.Normalize(saved);
    }

    internal static void SetLanguage(Context context, string language)
    {
        string normalized = NOVORA.Localization.NLLocalization.Normalize(language);
        context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.Edit()?.PutString(LanguageKey, normalized)?.Apply();
        NOVORA.Localization.NLLocalization.SetLanguage(normalized);
    }
}
