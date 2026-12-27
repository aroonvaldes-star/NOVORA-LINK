using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace NOVORA.Linux;

internal static class LinuxTheme
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    private static readonly Dictionary<string, string> LightColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#0b1220"] = "#F4F6FB",
        ["#111c2c"] = "#E9EDF4",
        ["#131f31"] = "#FFFFFF",
        ["#26364d"] = "#D7DDE8",
        ["#f1f5f9"] = "#121722",
        ["#a8b7ca"] = "#657087",
        ["#60a5fa"] = "#304FFE",
        ["#2563eb"] = "#304FFE",
        ["#8fa3bd"] = "#657087",
        ["#1d3150"] = "#E6EBFF",
        ["#cbd5e1"] = "#121722",
        ["#172b45"] = "#EAF0FF",
        ["#93c5fd"] = "#304FFE",
        ["#7c2d12"] = "#FFF0E1",
        ["#fdba74"] = "#976C00",
        ["#18283d"] = "#EAF0FF",
        ["#314761"] = "#C1CFFF",
        ["#dbe5f1"] = "#121722",
        ["#1b2a3e"] = "#EDF1F8",
        ["#34475f"] = "#D7DDE8",
        ["#3a2a19"] = "#FFF4D6",
        ["#fcd34d"] = "#976C00",
        ["#22c55e"] = "#16845B",
        ["#f87171"] = "#B3262E"
    };

    private static readonly List<(WeakReference<SolidColorBrush> Brush, string DarkColor)> Brushes = [];
    private static string _theme = Light;

    public static string Current => _theme;
    public static bool IsDark => _theme == Dark;
    public static event EventHandler? Changed;

    public static void Load()
    {
        string path = GetThemePath();
        if (File.Exists(path))
        {
            string value = File.ReadAllText(path).Trim();
            if (value is not (Dark or Light))
                throw new InvalidDataException($"El tema guardado no es válido: {path}");
            _theme = value;
        }
        ApplyAvaloniaTheme();
    }

    public static void Apply(string theme)
    {
        if (theme is not (Dark or Light))
            throw new ArgumentOutOfRangeException(nameof(theme), "El tema debe ser Dark o Light.");

        _theme = theme;
        ApplyAvaloniaTheme();
        for (int index = Brushes.Count - 1; index >= 0; index--)
        {
            if (!Brushes[index].Brush.TryGetTarget(out SolidColorBrush? brush))
            {
                Brushes.RemoveAt(index);
                continue;
            }
            brush.Color = Color.Parse(LinuxVisualPalette.Resolve(Brushes[index].DarkColor, theme));
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Save()
    {
        string path = GetThemePath();
        string directory = Path.GetDirectoryName(path)
            ?? throw new InvalidOperationException("No se pudo resolver el directorio de configuración del tema.");
        Directory.CreateDirectory(directory);
        PlatformRuntime.ApplyPrivateDirectoryPermissions(directory);

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.WriteThrough
            };
            PlatformRuntime.ApplyPrivateFileMode(options);

            using (var file = new FileStream(temporary, options))
            using (var writer = new StreamWriter(file))
            {
                writer.Write(_theme);
                writer.Flush();
                file.Flush(true);
            }
            File.Move(temporary, path, true);
            PlatformRuntime.ApplyPrivateFilePermissions(path);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public static SolidColorBrush CreateBrush(string color)
    {
        string normalized = color.ToUpperInvariant();
        var brush = new SolidColorBrush(Color.Parse(LinuxVisualPalette.Resolve(normalized, _theme)));
        Brushes.Add((new WeakReference<SolidColorBrush>(brush), normalized));
        return brush;
    }

    internal static string ResolveColor(string color, string theme) =>
        theme == Light && LightColors.TryGetValue(color, out string? lightColor)
            ? lightColor
            : color;

    public static string LoadLanguage()
    {
        string path = Path.Combine(Path.GetDirectoryName(GetThemePath())!, "language.txt");
        string lang = File.Exists(path) ? File.ReadAllText(path).Trim() : NOVORA.Localization.NLLocalization.CurrentLanguage;
        string normalized = NOVORA.Localization.NLLocalization.Normalize(lang);
        NOVORA.Localization.NLLocalization.SetLanguage(normalized);
        return normalized;
    }

    public static void SetLanguage(string language)
    {
        string normalized = NOVORA.Localization.NLLocalization.Normalize(language);
        string path = Path.Combine(Path.GetDirectoryName(GetThemePath())!, "language.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, normalized);
        NOVORA.Localization.NLLocalization.SetLanguage(normalized);
    }

    public static string GetAssetPath(string assetName) =>
        Path.Combine(AppContext.BaseDirectory, "Assets", assetName);

    private static WindowIcon? _darkIcon;
    private static bool _darkIconLoaded;
    private static WindowIcon? _lightIcon;
    private static bool _lightIconLoaded;

    /// <summary>
    /// Icon shared by every top-level window (main window and dialogs), loaded per theme from
    /// <c>Assets/novora-dark.ico</c> / <c>Assets/novora-light.ico</c> (with <c>Assets/NLAssetNovoraLogo.png</c>
    /// and <c>Assets/novora.ico</c> fallback). Returns null when unavailable so a missing icon never prevents
    /// the application from starting.
    /// </summary>
    public static WindowIcon? AppIcon
    {
        get
        {
            if (IsDark)
            {
                if (!_darkIconLoaded)
                {
                    _darkIconLoaded = true;
                    _darkIcon = LoadThemeIcon("novora-dark.ico");
                }
                return _darkIcon;
            }

            if (!_lightIconLoaded)
            {
                _lightIconLoaded = true;
                _lightIcon = LoadThemeIcon("novora-light.ico");
            }
            return _lightIcon;
        }
    }

    private static WindowIcon? LoadThemeIcon(string themedIcoName)
    {
        try
        {
            string themedPath = GetAssetPath(themedIcoName);
            string pngPath = GetAssetPath("NLAssetNovoraLogo.png");
            string iconPath = File.Exists(themedPath)
                ? themedPath
                : (File.Exists(pngPath) ? pngPath : GetAssetPath("novora.ico"));
            using var stream = File.OpenRead(iconPath);
            return new WindowIcon(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    public static void ApplyIcon(Window window)
    {
        if (AppIcon is { } icon)
            window.Icon = icon;
    }

    private static void ApplyAvaloniaTheme()
    {
        if (Application.Current is { } application)
            {
            application.RequestedThemeVariant = _theme == Dark ? ThemeVariant.Dark : ThemeVariant.Light;
            LinuxVisualPalette.ApplyResources(application, _theme);
        }
    }

    private static string GetThemePath() =>
        Path.Combine(PlatformRuntime.GetConfigDirectory(), "theme");
}
