using System.Windows;
using System.Windows.Media;
using WpfApplication = System.Windows.Application;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;

namespace NOVORA.Service;

/// <summary>
/// Paleta visual central de NOVORA-LINK 1.4.
/// NLUIWindowMain y los controles consumen estos recursos mediante DynamicResource,
/// por lo que Dark/Light se actualizan sin dejar colores claros u oscuros aislados.
/// </summary>
public static class NLServiceTheme
{
    public const string Dark = "Dark";
    public const string Light = "Light";

    public static string CurrentTheme { get; private set; } = Light;

    public static void Apply(string? theme)
    {
        string selected =
            string.Equals(
                theme,
                Light,
                StringComparison.OrdinalIgnoreCase)
                ? Light
                : Dark;

        CurrentTheme = selected;

        NLServiceBrandTheme.Apply(selected);

        ResourceDictionary resources =
            WpfApplication.Current.Resources;

        bool dark =
            selected == Dark;

        // ============================================================
        // PLATINUM AIR / DARK CARBON (sincronizado con LinuxVisualPalette)
        // ============================================================

        SetGradient(resources, "WindowBrush", dark ? "#070912" : "#F7F9FD", dark ? "#0D152B" : "#E6ECF8", dark ? "#06080F" : "#F3F6FC");
        SetBrush(resources, "PanelBrush", dark ? "#D9111726" : "#EBFFFFFF");
        SetBrush(resources, "PanelBrush2", dark ? "#D9171F33" : "#F2EDF2FA");
        SetBrush(resources, "SectionHeaderBrush", dark ? "#D9151C2E" : "#EBEEF2F8");
        SetBrush(resources, "BorderBrush", dark ? "#8C3E4D6B" : "#BCC2CFDD");
        SetBrush(resources, "WindowBorderBrush", dark ? "#36435E" : "#B8C3D2");
        SetGradient(resources, "GlassEdgeBrush", dark ? "#40FFFFFF" : "#CCFFFFFF", dark ? "#0AFFFFFF" : "#33D7DDE8");

        // ============================================================
        // TEXTO GENERAL
        // ============================================================

        SetBrush(resources, "TextBrush", dark ? "#F5F7F9" : "#101622");
        SetBrush(resources, "MutedBrush", dark ? "#B8C2D6" : "#475269");

        // ============================================================
        // IDENTIDAD NOVORA
        // ============================================================

        SetBrush(resources, "BlueBrush", dark ? "#2443E6" : "#2443E6");

        // Texto azul: mas brillante en Dark y mas oscuro en Light
        // para mantener contraste legible.
        SetBrush(resources, "AccentTextBrush", dark ? "#7B93FF" : "#2443E6");
        SetBrush(resources, "BlueDarkBrush", dark ? "#435EFF" : "#435EFF");
        // En Dark usamos el mismo azul de acción que en Light: el texto debe ser blanco.
        SetBrush(resources, "PrimaryTextBrush", dark ? "#FFFFFF" : "#FFFFFF");
        SetBrush(resources, "CyanBrush", dark ? "#2443E6" : "#2443E6");
        SetBrush(resources, "PurpleBrush", dark ? "#C1B0FF" : "#6045BA");

        // ============================================================
        // ESTADOS
        // ============================================================

        SetBrush(resources, "GreenBrush", dark ? "#2ED192" : "#0F6B48");
        SetBrush(resources, "OrangeBrush", dark ? "#FFC666" : "#7C5600");
        SetBrush(resources, "TrackBrush", dark ? "#2B3447" : "#CFD6E3");
        SetBrush(resources, "BatteryTrackBrush", dark ? "#232B3B" : "#DCE2EC");
        SetBrush(resources, "BatteryTextBrush", dark ? "#FFFFFF" : "#101622");

        // ============================================================
        // ENTRADAS Y COMBOBOX
        // ============================================================

        SetBrush(resources, "InputBackgroundBrush", dark ? "#101521" : "#FFFFFF");
        SetBrush(resources, "InputForegroundBrush", dark ? "#F5F7F9" : "#101622");
        SetBrush(resources, "InputBorderBrush", dark ? "#3F4D6B" : "#B8C3D2");
        SetBrush(resources, "InputHoverBorderBrush", dark ? "#435EFF" : "#2443E6");
        SetBrush(resources, "InputHoverBackgroundBrush", dark ? "#1A2340" : "#EAEFFF");
        SetBrush(resources, "InputSelectedBackgroundBrush", dark ? "#223059" : "#E0E7FF");

        // ============================================================
        // TARJETAS DE INFORMACION / ESTADO
        // ============================================================

        SetBrush(resources, "SuccessBackgroundBrush", dark ? "#153328" : "#E9F6EF");
        SetBrush(resources, "SuccessBorderBrush", dark ? "#2D644E" : "#ADD9C1");
        SetBrush(resources, "SuccessTextBrush", dark ? "#8CE0B8" : "#115C3B");

        SetBrush(resources, "InfoBackgroundBrush", dark ? "#141D38" : "#EAF0FF");
        SetBrush(resources, "InfoBorderBrush", dark ? "#2D4073" : "#B4C5FF");
        SetBrush(resources, "InfoTextBrush", dark ? "#8FA4FF" : "#2443E6");

        // ============================================================
        // BARRA SUPERIOR / SUPERFICIE AZUL
        // ============================================================

        SetBrush(resources, "TitleBarBrush", dark ? "#D90E1320" : "#EBE9EDF4");

        // Texto que va ENCIMA de las tarjetas azules de la cabecera.
        // Lo dejamos bonito tanto en Dark como en Light.
        SetBrush(resources, "TitleSurfaceTextBrush", dark ? "#FFFFFF" : "#101622");
        SetBrush(resources, "TitleSurfaceAccentBrush", dark ? "#8CE0B8" : "#0F6B48");
        SetBrush(resources, "TitleSurfaceMutedBrush", dark ? "#CFD8EC" : "#475269");

        // ============================================================
        // CONSOLA
        // ============================================================

        SetBrush(resources, "ConsoleBackgroundBrush", dark ? "#0A0E17" : "#F8FAFD");
        SetBrush(resources, "ConsoleForegroundBrush", dark ? "#E2E8F5" : "#1F2838");

        // ============================================================
        // ERRORES
        // ============================================================

        SetBrush(resources, "DangerForegroundBrush", dark ? "#FF9494" : "#A51D24");
        SetBrush(resources, "DangerBorderBrush", dark ? "#713940" : "#E6A7AD");
        SetBrush(resources, "DangerBackgroundBrush", dark ? "#2A191D" : "#FFF0F1");
    }

    private static void SetBrush(
        ResourceDictionary resources,
        string key,
        string hex)
    {
        resources[key] =
            new SolidColorBrush(
                (WpfColor)WpfColorConverter.ConvertFromString(hex));
    }

    // Degradado diagonal con los colores repartidos a lo largo del recorrido.
    private static void SetGradient(
        ResourceDictionary resources,
        string key,
        params string[] hexes)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1),
        };

        for (int i = 0; i < hexes.Length; i++)
        {
            brush.GradientStops.Add(
                new GradientStop(
                    (WpfColor)WpfColorConverter.ConvertFromString(hexes[i]),
                    hexes.Length == 1 ? 0 : (double)i / (hexes.Length - 1)));
        }

        resources[key] = brush;
    }
}
