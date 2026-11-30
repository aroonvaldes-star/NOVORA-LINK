using Avalonia;
using Avalonia.Media;

namespace NOVORA.Linux;

// Values transcribed from Windows NLServiceTheme, Platinum Air / Dark Carbon.
internal static class LinuxVisualPalette
{
    private static readonly Dictionary<string, (string Dark, string Light)> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PanelBrush"] = ("#D9141B1E", "#EBFFFFFF"),
        ["PanelBrush2"] = ("#D91C2629", "#F2EDF2FA"),
        ["SectionHeaderBrush"] = ("#D91A2224", "#EBEEF2F8"),
        ["BorderBrush"] = ("#8C4B5E64", "#BCC2CFDD"),
        ["WindowBorderBrush"] = ("#455257", "#B8C3D2"),
        ["TextBrush"] = ("#F5F7F9", "#101622"),
        ["MutedBrush"] = ("#C2CCD0", "#475269"),
        ["BlueBrush"] = ("#35D7E9", "#2443E6"),
        ["AccentTextBrush"] = ("#5BE3F2", "#2443E6"),
        ["BlueDarkBrush"] = ("#6EE9F5", "#435EFF"),
        ["PrimaryTextBrush"] = ("#0A0F11", "#FFFFFF"),
        ["CyanBrush"] = ("#35D7E9", "#2443E6"),
        ["PurpleBrush"] = ("#C1B0FF", "#6045BA"),
        ["GreenBrush"] = ("#2ED192", "#0F6B48"),
        ["OrangeBrush"] = ("#FFC666", "#7C5600"),
        ["TrackBrush"] = ("#303B3F", "#CFD6E3"),
        ["BatteryTrackBrush"] = ("#273034", "#DCE2EC"),
        ["BatteryTextBrush"] = ("#FFFFFF", "#101622"),
        ["InputBackgroundBrush"] = ("#121719", "#FFFFFF"),
        ["InputForegroundBrush"] = ("#F5F7F9", "#101622"),
        ["InputBorderBrush"] = ("#4C5A5F", "#B8C3D2"),
        ["InputHoverBorderBrush"] = ("#35D7E9", "#2443E6"),
        ["InputHoverBackgroundBrush"] = ("#1B292D", "#EAEFFF"),
        ["InputSelectedBackgroundBrush"] = ("#20363B", "#E0E7FF"),
        ["SuccessBackgroundBrush"] = ("#153328", "#E9F6EF"),
        ["SuccessBorderBrush"] = ("#2D644E", "#ADD9C1"),
        ["SuccessTextBrush"] = ("#8CE0B8", "#115C3B"),
        ["InfoBackgroundBrush"] = ("#122A31", "#EAF0FF"),
        ["InfoBorderBrush"] = ("#28525C", "#B4C5FF"),
        ["InfoTextBrush"] = ("#7EE0EC", "#2443E6"),
        ["TitleBarBrush"] = ("#D911181A", "#EBE9EDF4"),
        ["TitleSurfaceTextBrush"] = ("#FFFFFF", "#101622"),
        ["TitleSurfaceAccentBrush"] = ("#8CE0B8", "#0F6B48"),
        ["TitleSurfaceMutedBrush"] = ("#D7E1DF", "#475269"),
        ["ConsoleBackgroundBrush"] = ("#0A0F11", "#F8FAFD"),
        ["ConsoleForegroundBrush"] = ("#E2EAEB", "#1F2838"),
        ["DangerForegroundBrush"] = ("#FF9494", "#A51D24"),
        ["DangerBorderBrush"] = ("#713940", "#E6A7AD"),
        ["DangerBackgroundBrush"] = ("#2A191D", "#FFF0F1"),
    };
    private static readonly Dictionary<string,string> Legacy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#111c2c"]="TitleBarBrush", ["#131f31"]="PanelBrush", ["#26364d"]="BorderBrush",
        ["#f1f5f9"]="TextBrush", ["#dbe5f1"]="TextBrush", ["#cbd5e1"]="TextBrush",
        ["#a8b7ca"]="MutedBrush", ["#8fa3bd"]="MutedBrush", ["#60a5fa"]="BlueBrush",
        ["#2563eb"]="BlueBrush", ["#93c5fd"]="AccentTextBrush", ["#22c55e"]="GreenBrush",
        ["#f87171"]="DangerForegroundBrush", ["#fbbf24"]="OrangeBrush",
        ["#fcd34d"]="OrangeBrush", ["#1b2a3e"]="InputBackgroundBrush",
        ["#34475f"]="InputBorderBrush", ["#18283d"]="PanelBrush2", ["#314761"]="BorderBrush",
        ["#172b45"]="InfoBackgroundBrush", ["#1d3150"]="InputSelectedBackgroundBrush"
    };
    public static string Resolve(string color, string theme)
    {
        string key=Legacy.GetValueOrDefault(color,color);
        return Colors.TryGetValue(key,out var pair) ? theme==LinuxTheme.Dark ? pair.Dark : pair.Light : LinuxTheme.ResolveColor(color,theme);
    }
    public static IBrush Surface(string key,string theme)
    {
        bool dark=theme==LinuxTheme.Dark;
        string[]? stops=key switch
        {
            "WindowBrush" => dark ? ["#05080A","#0B171B","#050809"] : ["#F7F9FD","#E6ECF8","#F3F6FC"],
            "GlassEdgeBrush" => dark ? ["#40FFFFFF","#0AFFFFFF"] : ["#CCFFFFFF","#33D7DDE8"],
            _=>null
        };
        if(stops is null) return new SolidColorBrush(Color.Parse(Resolve(key,theme)));
        var brush=new LinearGradientBrush { StartPoint=new RelativePoint(0,0,RelativeUnit.Relative), EndPoint=new RelativePoint(1,1,RelativeUnit.Relative) };
        for(int i=0;i<stops.Length;i++) brush.GradientStops.Add(new GradientStop(Color.Parse(stops[i]),(double)i/(stops.Length-1)));
        return brush;
    }
    public static void ApplyResources(Application application,string theme)
    {
        foreach(string key in Colors.Keys) application.Resources[key]=Surface(key,theme);
        application.Resources["WindowBrush"]=Surface("WindowBrush",theme);
        application.Resources["GlassEdgeBrush"]=Surface("GlassEdgeBrush",theme);
    }
}
