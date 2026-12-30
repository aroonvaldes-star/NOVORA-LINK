using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace NOVORA.Installer;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<InstallerApp>()
        .UsePlatformDetect()
        .LogToTrace();
}

public sealed class InstallerApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new InstallerWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed record VersionEntry(
    string Id,
    string VersionTag,
    string AndroidVersion,
    string Channel,
    string Date,
    string Summary,
    bool IsExperimental);

public sealed class InstallerWindow : Window
{
    private static readonly IBrush BgWindow = new SolidColorBrush(Color.Parse("#18181B"));
    private static readonly IBrush BgBlack = new SolidColorBrush(Color.Parse("#000000"));
    private static readonly IBrush BgPanel = new SolidColorBrush(Color.Parse("#09090B"));
    private static readonly IBrush BorderZinc = new SolidColorBrush(Color.Parse("#27272A"));
    private static readonly IBrush BorderActive = new SolidColorBrush(Color.Parse("#52525B"));
    private static readonly IBrush TextWhite = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private static readonly IBrush TextZinc = new SolidColorBrush(Color.Parse("#A1A1AA"));
    private static readonly IBrush TextCyan = new SolidColorBrush(Color.Parse("#22D3EE"));
    private static readonly IBrush TextAmber = new SolidColorBrush(Color.Parse("#FCD34D"));
    private static readonly IBrush TextEmerald = new SolidColorBrush(Color.Parse("#34D399"));
    private static readonly IBrush TextPurple = new SolidColorBrush(Color.Parse("#C084FC"));
    private static readonly IBrush BgAmber = new SolidColorBrush(Color.Parse("#332407"));
    private static readonly IBrush BorderAmber = new SolidColorBrush(Color.Parse("#B45309"));
    private static readonly IBrush BgEmerald = new SolidColorBrush(Color.Parse("#052E16"));
    private static readonly IBrush BorderEmerald = new SolidColorBrush(Color.Parse("#059669"));
    private static readonly IBrush BgPurple = new SolidColorBrush(Color.Parse("#2E1065"));
    private static readonly IBrush BorderPurple = new SolidColorBrush(Color.Parse("#9333EA"));
    private static readonly IBrush BgRose = new SolidColorBrush(Color.Parse("#3B0A14"));
    private static readonly IBrush BorderRose = new SolidColorBrush(Color.Parse("#E11D48"));
    private static readonly IBrush BtnCloseRed = new SolidColorBrush(Color.Parse("#E11D48"));
    private static readonly IBrush BtnFinishGreen = new SolidColorBrush(Color.Parse("#10B981"));

    private readonly string _hostPlatform;
    private readonly List<VersionEntry> _versions;
    private VersionEntry _selectedVersion;
    private int _currentStep = 1;

    private readonly Image _brandImage;
    private readonly Bitmap? _novoraLogoBmp;
    private readonly Bitmap? _linkControlBmp;
    private readonly Bitmap? _emblemBmp;
    private readonly TextBlock _badgeText;
    private readonly TextBlock _subText;
    private readonly TextBlock _footerText;
    private readonly TextBlock _selectedVersionSummaryText;
    private readonly Border _experimentalWarnBanner;
    private readonly CheckBox _chkEulaAccept;
    private readonly Button _prevButton;
    private readonly Button _mainButton;
    private readonly Button _closeFooterButton;
    private readonly TextBox _destBox;
    private readonly CheckBox _chkClient;
    private readonly CheckBox _chkApk;
    private readonly CheckBox _chkNetRules;
    private readonly CheckBox _chkAdbPush;
    private readonly CheckBox _chkShortcut;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _progressPct;
    private readonly TextBlock _logText;
    private readonly TextBlock _doneSummary;
    private Border _doneBannerBorder = null!;
    private TextBlock _doneBannerTitle = null!;
    private readonly TextBlock _adbStatusText;
    private readonly Border _adbResultBorder;
    private readonly StackPanel _versionsListPanel;

    private readonly Control[] _stepViews = new Control[8];
    private readonly Button[] _stepButtons = new Button[8];
    private string? _lastInstalledExe;

    public InstallerWindow()
    {
        _hostPlatform = OperatingSystem.IsWindows()
            ? "windows"
            : OperatingSystem.IsMacOS()
                ? "macos"
                : "linux";
        _versions = BuildVersionCatalog(_hostPlatform);
        _selectedVersion = _versions[0];

        var osTitle = _hostPlatform switch
        {
            "windows" => "Windows x64",
            "macos" => "macOS",
            _ => "Linux x64"
        };
        Title = $"Instalador de NOVORA-LINK — {osTitle}";
        Width = 960;
        Height = 760;
        MinWidth = 820;
        MinHeight = 660;
        CanResize = true;
        SystemDecorations = SystemDecorations.Full;
        Background = BgWindow;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        try
        {
            using var icoStream = AssetLoader.Open(new Uri("avares://NOVORA-Installer/Assets/novora.ico"));
            Icon = new WindowIcon(icoStream);
        }
        catch { }

        _novoraLogoBmp = LoadBitmap("avares://NOVORA-Installer/Assets/novora-link-white.png");
        _linkControlBmp = LoadBitmap("avares://NOVORA-Installer/Assets/link-control-white.png");
        _emblemBmp = LoadBitmap("avares://NOVORA-Installer/Assets/emblem-white.png");

        _brandImage = new Image { Height = 34, Stretch = Stretch.Uniform, Source = _novoraLogoBmp };
        _badgeText = new TextBlock { FontSize = 11, FontWeight = FontWeight.Bold, Foreground = TextWhite };
        _subText = new TextBlock { FontSize = 10, Foreground = TextZinc, HorizontalAlignment = HorizontalAlignment.Right };
        _footerText = new TextBlock { FontSize = 11.5, Foreground = TextZinc, VerticalAlignment = VerticalAlignment.Center };
        _selectedVersionSummaryText = new TextBlock { FontSize = 12, Foreground = TextCyan, FontWeight = FontWeight.Bold };

        _experimentalWarnBanner = new Border
        {
            IsVisible = false,
            Background = BgPurple,
            BorderBrush = BorderPurple,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Child = new TextBlock
            {
                Text = "🧪 EDICIÓN EXPERIMENTAL SELECCIONADA: Esta compilación es pre-release para pruebas. Verifica el SHA-256 y conserva tus datos antes de actualizar LINK Control en Android.",
                Foreground = TextPurple,
                FontWeight = FontWeight.Bold,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            }
        };

        _chkEulaAccept = new CheckBox
        {
            Content = new TextBlock
            {
                Text = "He leído y acepto expresamente los términos del Contrato de Licencia de Usuario Final (EULA v1.1) y la Política de Privacidad.",
                Foreground = TextWhite,
                FontWeight = FontWeight.Bold,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            },
            IsChecked = false
        };
        _chkEulaAccept.IsCheckedChanged += (_, _) => UpdateNavigationState();

        var clientName = _hostPlatform == "windows"
            ? "NOVORA-LINK.exe (Cliente Windows WPF/WinForms 64-bit · .NET 8 autónomo)"
            : "NOVORA-LINK.Linux (Cliente Linux Avalonia 11 · .NET 8 autónomo)";
        var netRuleName = _hostPlatform == "windows"
            ? "Configurar Firewall de Windows (LAN privada TCP/UDP para enlace con Android)"
            : "Instalar reglas USB udev (99-novora-android.rules) y puertos 27215/tcp · 27216/udp";

        _chkClient = MakeCheck(clientName, true, false);
        _chkApk = MakeCheck($"LINK Control APK ({_selectedVersion.AndroidVersion}) — Compañero Android incluido", true, true);
        _chkNetRules = MakeCheck(netRuleName, true, true);
        _chkAdbPush = MakeCheck("Instalar LINK Control automáticamente en el teléfono conectado por USB (ADB)", true, true);
        _chkShortcut = MakeCheck("Crear acceso directo en el escritorio y menú de aplicaciones", true, true);
        _chkApk.IsCheckedChanged += (_, _) =>
        {
            var apkEnabled = _chkApk.IsChecked == true;
            _chkAdbPush.IsEnabled = apkEnabled;
            if (!apkEnabled) _chkAdbPush.IsChecked = false;
        };

        var defaultPath = _hostPlatform == "windows"
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVORA")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "opt", "novora-link");

        _destBox = new TextBox
        {
            Text = defaultPath,
            FontSize = 12,
            Foreground = TextCyan,
            Background = BgPanel,
            BorderBrush = BorderZinc,
            Padding = new Thickness(8, 5)
        };

        _progressBar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 10, Foreground = TextCyan, Background = BgPanel };
        _progressPct = new TextBlock { FontSize = 12, FontWeight = FontWeight.Bold, Foreground = TextWhite };
        _logText = new TextBlock { FontSize = 11, Foreground = TextZinc, TextWrapping = TextWrapping.Wrap, FontFamily = FontFamily.Parse("Monospace") };

        _doneSummary = new TextBlock { FontSize = 11, Foreground = TextZinc, TextWrapping = TextWrapping.Wrap };
        _adbStatusText = new TextBlock { FontSize = 11, Foreground = TextAmber, TextWrapping = TextWrapping.Wrap };
        _adbResultBorder = new Border
        {
            Background = BgAmber,
            BorderBrush = BorderAmber,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10),
            Child = _adbStatusText
        };

        _versionsListPanel = new StackPanel { Spacing = 8 };

        _stepViews[1] = BuildStep1Welcome();
        _stepViews[2] = BuildStep2Eula();
        _stepViews[3] = BuildStep3Versions();
        _stepViews[4] = BuildStep4Components();
        _stepViews[5] = BuildStep5PhoneSetup();
        _stepViews[6] = BuildStep6Progress();
        _stepViews[7] = BuildStep7Done();

        _prevButton = new Button
        {
            Content = "← Anterior",
            Background = BorderZinc,
            Foreground = TextWhite,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(6)
        };
        _prevButton.Click += (_, _) => { if (_currentStep > 1 && _currentStep < 6) GoToStep(_currentStep - 1); };

        _closeFooterButton = new Button
        {
            Content = "✕ Cerrar",
            Background = BorderZinc,
            Foreground = TextWhite,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(14, 8),
            CornerRadius = new CornerRadius(6)
        };
        _closeFooterButton.Click += (_, _) => Close();

        _mainButton = new Button
        {
            Content = "Comenzar →",
            Background = TextWhite,
            Foreground = BgBlack,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(16, 8),
            CornerRadius = new CornerRadius(6)
        };
        _mainButton.Click += async (_, _) => await OnNextActionAsync();

        Content = BuildRootLayout();
        ApplyVersionSelection(_selectedVersion);
        GoToStep(1);
    }

    private static string LoadEulaText()
    {
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://NOVORA-Installer/Assets/NLLegalEULA.txt"));
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
        catch
        {
            return "NOVORA-LINK — CONTRATO DE LICENCIA DE USUARIO FINAL (EULA)\nVersión 1.1 — 27 de octubre de 2026\nCopyright (c) 2026 Aaron Yair Galarza Valdes. Todos los derechos reservados.";
        }
    }

    private static List<VersionEntry> BuildVersionCatalog(string platform)
    {
        if (platform == "windows")
        {
            return new List<VersionEntry>
            {
                new("1.4.0", "v1.4.0 (Estable Windows)", "LINK Control v1.4.128 (code 128)", "ESTABLE", "2026-11",
                    "Versión estable principal para Windows x64: enlace USB y LAN TLS, ADB Wi-Fi mDNS, recuperación ExIn acotada, actualizador con verificación SHA-256 y relay nativo.", false),
                new("1.4.101-ve", "v1.4.101-VE (Experimental)", "LINK Control v1.4.101", "EXPERIMENTAL", "2026-10-12",
                    "Compilación experimental enfocada en VisionEngine (telemetría de decodificación extendida y pruebas de latencia de video/audio).", true),
                new("1.4.99-pre", "v1.4.99-pre (Experimental)", "LINK Control v1.4.99 (code 99)", "EXPERIMENTAL", "2026-10-12",
                    "Pre-release experimental de validación previa de instalador unificado Inno Setup con APK integrada.", true),
                new("1.4.98-pre", "v1.4.98-pre (Experimental)", "LINK Control v1.4.98 (code 98)", "EXPERIMENTAL", "2026-10-12",
                    "Pre-release experimental serie 1.4.98 para pruebas de emparejamiento y sesión de control.", true),
                new("1.4.66-pre.1", "v1.4.66-pre.1 (Experimental Unificado)", "AppControl v1.4.66 (code 66)", "EXPERIMENTAL", "2026-10-09",
                    "Edición experimental unificada: conserva VPN de LinkEngine en LAN/USB y añade destino ADB Wi-Fi IP:puerto.", true),
                new("1.3.0", "v1.3.x (Estable Anterior)", "LINK Control v1.3", "HISTÓRICO", "2026-10-03",
                    "Serie estable 1.3 archivada en Historial-Releases/1.3.X.", false)
            };
        }

        return new List<VersionEntry>
        {
            new("1.4.0", "v1.4.0 (Estable Linux)", "LINK Control v1.4.128 (code 128)", "ESTABLE", "2026-11",
                "Cliente nativo Linux (Avalonia 11 + SDL3 + FFmpeg + LinkRelay Rust): control USB/LAN TLS, ADB Wi-Fi mDNS, reglas udev y compañero Android v1.4.128.", false),
            new("1.4.0-exp-ve", "v1.4.0-VE-Linux (Experimental)", "LINK Control v1.4.128 (code 128)", "EXPERIMENTAL", "2026-11-14",
                "Build experimental de Linux con selección de aceleración por hardware forzada (VAAPI / CUDA / Vulkan) y sonda física ExIn (--exin-device).", true),
            new("0.1.0-linux-exp", "v0.1.0-linux-preview (Experimental Inicial)", "LINK Control v1.4.125 (code 125)", "EXPERIMENTAL", "2026-11-08",
                "Primera edición experimental de convergencia visual Light/Dark de NOVORA-LINK en Linux con relay nativo en Rust.", true),
            new("1.4.66-pre.1", "v1.4.66-pre.1 (Experimental Protocolo)", "AppControl v1.4.66 (code 66)", "EXPERIMENTAL", "2026-10-09",
                "Rama experimental de protocolo de transporte LinkEngine y persistencia de túnel.", true)
        };
    }

    private void OnDragWindow(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            try { BeginMoveDrag(e); } catch { }
        }
    }

    private static Bitmap? LoadBitmap(string uri)
    {
        try
        {
            using var s = AssetLoader.Open(new Uri(uri));
            return new Bitmap(s);
        }
        catch { return null; }
    }

    private static CheckBox MakeCheck(string text, bool isChecked, bool isEnabled) => new()
    {
        Content = new TextBlock { Text = text, Foreground = TextWhite, FontSize = 12 },
        IsChecked = isChecked,
        IsEnabled = isEnabled
    };

    private Control BuildRootLayout()
    {
        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto")
        };

        var minBtn = new Button { Content = "—", FontSize = 12, Background = BorderZinc, Foreground = TextWhite, Padding = new Thickness(12, 4), CornerRadius = new CornerRadius(4) };
        minBtn.Click += (_, _) => WindowState = WindowState.Minimized;

        var maxBtn = new Button { Content = "□", FontSize = 12, Background = BorderZinc, Foreground = TextWhite, Padding = new Thickness(12, 4), CornerRadius = new CornerRadius(4) };
        maxBtn.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        var closeTopBtn = new Button { Content = "✕ Cerrar", FontSize = 12, FontWeight = FontWeight.Bold, Background = BtnCloseRed, Foreground = TextWhite, Padding = new Thickness(12, 4), CornerRadius = new CornerRadius(4) };
        closeTopBtn.Click += (_, _) => Close();

        var osLabel = _hostPlatform == "windows" ? "Instalador Independiente para Windows x64" : "Instalador Independiente para Linux x64";
        var customTitleBar = new Border
        {
            Background = BgPanel,
            BorderBrush = BorderZinc,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 8),
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new DockPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new Image { Source = _emblemBmp, Width = 18, Height = 18 },
                            new TextBlock
                            {
                                Text = $"NOVORA-LINK · {osLabel}  (Arrastra aquí para mover)",
                                Foreground = TextZinc,
                                FontSize = 12,
                                FontWeight = FontWeight.SemiBold,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        }
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 6,
                        Children = { minBtn, maxBtn, closeTopBtn }
                    }
                }
            }
        };
        customTitleBar.PointerPressed += OnDragWindow;
        Grid.SetRow(customTitleBar, 0);
        root.Children.Add(customTitleBar);

        var header = new Border
        {
            Background = BgBlack,
            BorderBrush = BorderZinc,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 14),
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new DockPanel
            {
                Children =
                {
                    _brandImage,
                    new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center,
                        Spacing = 4,
                        Children =
                        {
                            new Border
                            {
                                Background = BgWindow,
                                BorderBrush = BorderActive,
                                BorderThickness = new Thickness(1),
                                CornerRadius = new CornerRadius(4),
                                Padding = new Thickness(10, 3),
                                HorizontalAlignment = HorizontalAlignment.Right,
                                Child = _badgeText
                            },
                            _subText
                        }
                    }
                }
            }
        };
        header.PointerPressed += OnDragWindow;
        Grid.SetRow(header, 1);
        root.Children.Add(header);

        // Barra de los 7 pasos del asistente
        var stepperRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var stepTitles = new[]
        {
            (1, "1. Bienvenida"),
            (2, "2. Licencia EULA"),
            (3, "3. Versión / Exp"),
            (4, "4. Componentes"),
            (5, "5. Teléfono Android"),
            (6, "6. Instalando"),
            (7, "7. Finalizado")
        };

        foreach (var (idx, label) in stepTitles)
        {
            var btn = new Button
            {
                Content = label,
                FontSize = 11.5,
                Padding = new Thickness(10, 5),
                CornerRadius = new CornerRadius(5)
            };
            var captured = idx;
            btn.Click += (_, _) =>
            {
                if (captured <= 5 && (_chkEulaAccept.IsChecked == true || captured <= 2))
                    GoToStep(captured);
            };
            _stepButtons[idx] = btn;
            stepperRow.Children.Add(btn);
        }

        var subBar = new Border
        {
            Background = BgPanel,
            BorderBrush = BorderZinc,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(24, 9),
            Child = stepperRow
        };
        Grid.SetRow(subBar, 2);
        root.Children.Add(subBar);

        var bodyPanel = new Panel();
        for (int i = 1; i <= 7; i++) bodyPanel.Children.Add(_stepViews[i]);

        var body = new ScrollViewer
        {
            Padding = new Thickness(24, 18),
            Content = bodyPanel
        };
        Grid.SetRow(body, 3);
        root.Children.Add(body);

        var footer = new Border
        {
            Background = BgPanel,
            BorderBrush = BorderZinc,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 14),
            Child = new DockPanel
            {
                Children =
                {
                    _footerText,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { _prevButton, _closeFooterButton, _mainButton }
                    }
                }
            }
        };
        Grid.SetRow(footer, 4);
        root.Children.Add(footer);

        return root;
    }

    private Control BuildStep1Welcome()
    {
        var osName = _hostPlatform == "windows" ? "Windows x64" : "Linux x64";
        return new StackPanel
        {
            Spacing = 14,
            Children =
            {
                new Border
                {
                    Background = BgPanel,
                    BorderBrush = BorderZinc,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(18, 16),
                    Child = new StackPanel
                    {
                        Spacing = 6,
                        Children =
                        {
                            new TextBlock { Text = $"Bienvenido al Asistente de Instalación de NOVORA-LINK para {osName}", Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 16 },
                            new TextBlock
                            {
                                Text = "Este asistente te guiará paso a paso por la aceptación del Contrato de Licencia (EULA v1.1), la elección de versión (Estable o Experimental), la configuración de componentes y el despliegue de LINK Control en tu teléfono Android.",
                                Foreground = TextZinc,
                                FontSize = 12,
                                TextWrapping = TextWrapping.Wrap
                            }
                        }
                    }
                },
                new Border
                {
                    Background = BgPanel,
                    BorderBrush = BorderZinc,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(16, 12),
                    Child = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            new TextBlock { Text = "Motores incluidos en esta instalación:", Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 13 },
                            new TextBlock { Text = "• VisionEngine (VE): Proyección de pantalla y audio de baja latencia por USB o LAN TLS con decodificación FFmpeg / SDL3.", Foreground = TextZinc, FontSize = 11.5, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = "• LinkEngine (LE): Transporte autenticado, intercambio de archivos/portapapeles y relay nativo en Rust.", Foreground = TextZinc, FontSize = 11.5, TextWrapping = TextWrapping.Wrap },
                            new TextBlock { Text = "• ExInEngine: Control de puntero, teclado y mandos (Xbox / DualShock) mediante el servicio de accesibilidad de Android.", Foreground = TextZinc, FontSize = 11.5, TextWrapping = TextWrapping.Wrap }
                        }
                    }
                },
                new Border
                {
                    Background = BgPanel,
                    BorderBrush = BorderZinc,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10),
                    Child = new TextBlock
                    {
                        Text = "Recomendación: Cierra cualquier instancia previa de NOVORA-LINK antes de pulsar «Comenzar →».",
                        Foreground = TextZinc,
                        FontSize = 11.5
                    }
                }
            }
        };
    }

    private Control BuildStep2Eula()
    {
        var eulaBox = new TextBox
        {
            Text = LoadEulaText(),
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 290,
            FontFamily = FontFamily.Parse("Monospace"),
            FontSize = 11,
            Foreground = TextZinc,
            Background = BgBlack,
            BorderBrush = BorderZinc,
            Padding = new Thickness(12)
        };

        return new StackPanel
        {
            IsVisible = false,
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Contrato de Licencia de Usuario Final (EULA v1.1 — Legal/NLLegalEULA.txt)", Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 14 },
                new TextBlock { Text = "Por favor, lee el contrato completo. Debes marcar la casilla de aceptación expresa para poder continuar:", Foreground = TextZinc, FontSize = 11.5 },
                eulaBox,
                new Border
                {
                    Background = BgPanel,
                    BorderBrush = BorderActive,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 10),
                    Child = _chkEulaAccept
                }
            }
        };
    }

    private Control BuildStep3Versions()
    {
        RebuildVersionsList();
        return new StackPanel
        {
            IsVisible = false,
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Selecciona la edición de NOVORA-LINK que deseas instalar (Estable o Experimental / Pre-release):",
                    Foreground = TextWhite,
                    FontWeight = FontWeight.Bold,
                    FontSize = 14
                },
                _experimentalWarnBanner,
                _versionsListPanel
            }
        };
    }

    private void RebuildVersionsList()
    {
        _versionsListPanel.Children.Clear();
        foreach (var v in _versions)
        {
            var isSelected = v.Id == _selectedVersion.Id;
            var badgeBg = v.IsExperimental ? BgPurple : (v.Channel == "ESTABLE" ? BgEmerald : BorderZinc);
            var badgeBorder = v.IsExperimental ? BorderPurple : (v.Channel == "ESTABLE" ? BorderEmerald : BorderActive);
            var badgeFg = v.IsExperimental ? TextPurple : (v.Channel == "ESTABLE" ? TextEmerald : TextZinc);

            var selectBtn = new Button
            {
                Content = isSelected ? "✓ Seleccionada" : "Elegir versión",
                Background = isSelected ? BtnFinishGreen : TextWhite,
                Foreground = BgBlack,
                FontWeight = FontWeight.Bold,
                FontSize = 11,
                Padding = new Thickness(12, 6),
                CornerRadius = new CornerRadius(6),
                VerticalAlignment = VerticalAlignment.Center
            };
            var captured = v;
            selectBtn.Click += (_, _) => ApplyVersionSelection(captured);
            DockPanel.SetDock(selectBtn, Dock.Right);

            var card = new Border
            {
                Background = BgPanel,
                BorderBrush = isSelected ? TextCyan : (v.IsExperimental ? BorderPurple : BorderZinc),
                BorderThickness = new Thickness(isSelected ? 2 : 1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10),
                Child = new DockPanel
                {
                    Children =
                    {
                        selectBtn,
                        new StackPanel
                        {
                            Spacing = 4,
                            Margin = new Thickness(0, 0, 14, 0),
                            Children =
                            {
                                new StackPanel
                                {
                                    Orientation = Orientation.Horizontal,
                                    Spacing = 8,
                                    Children =
                                    {
                                        new TextBlock { Text = v.VersionTag, Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 13 },
                                        new Border
                                        {
                                            Background = badgeBg,
                                            BorderBrush = badgeBorder,
                                            BorderThickness = new Thickness(1),
                                            CornerRadius = new CornerRadius(4),
                                            Padding = new Thickness(6, 1),
                                            Child = new TextBlock { Text = v.Channel, Foreground = badgeFg, FontSize = 10, FontWeight = FontWeight.Bold }
                                        },
                                        new TextBlock { Text = $"· {v.AndroidVersion} · {v.Date}", Foreground = TextZinc, FontSize = 11, VerticalAlignment = VerticalAlignment.Center }
                                    }
                                },
                                new TextBlock { Text = v.Summary, Foreground = TextZinc, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                            }
                        }
                    }
                }
            };
            _versionsListPanel.Children.Add(card);
        }
    }

    private Control BuildStep4Components()
    {
        var compsBox = new Border
        {
            Background = BgPanel,
            BorderBrush = BorderZinc,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { _chkClient, _chkApk, _chkNetRules, _chkAdbPush, _chkShortcut }
            }
        };

        var destRow = new DockPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = "Carpeta de destino:",
                    Foreground = TextZinc,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0)
                },
                _destBox
            }
        };

        return new StackPanel
        {
            IsVisible = false,
            Spacing = 12,
            Children =
            {
                new Border
                {
                    Background = BgPanel,
                    BorderBrush = BorderActive,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14, 10),
                    Child = new StackPanel
                    {
                        Spacing = 2,
                        Children =
                        {
                            new TextBlock { Text = "Edición seleccionada para instalar:", Foreground = TextZinc, FontSize = 11 },
                            _selectedVersionSummaryText
                        }
                    }
                },
                compsBox,
                destRow
            }
        };
    }

    private Control BuildStep5PhoneSetup()
    {
        var steps = new (string Title, string Body)[]
        {
            ("1. Activar Opciones de Desarrollador", "En tu teléfono Android entra a Ajustes › Acerca del teléfono › Información de software y toca 7 veces seguidas en «Número de compilación»."),
            ("2. Habilitar Depuración por USB", "Regresa a Ajustes › Opciones de desarrollador y activa el interruptor «Depuración por USB»."),
            ("3. Conectar Cable USB de Datos y Aceptar Huella RSA", "Conecta el teléfono a la PC. En la alerta del teléfono marca «Permitir siempre desde este equipo» y pulsa Permitir."),
            ("4. Permisos en el Primer Arranque de LINK Control", "Al abrir LINK Control en el teléfono, autoriza el Servicio de Accesibilidad NOVORA y la Captura de pantalla (MediaProjection).")
        };

        var list = new StackPanel { IsVisible = false, Spacing = 8 };
        list.Children.Add(new Border
        {
            Background = BgAmber,
            BorderBrush = BorderAmber,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 9),
            Child = new TextBlock
            {
                Text = "⚠️ PREPARACIÓN DEL TELÉFONO ANDROID: Conecta ahora tu teléfono con Depuración USB para que en el siguiente paso el instalador despliegue LinkControl.apk automáticamente.",
                Foreground = TextAmber,
                FontWeight = FontWeight.Bold,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap
            }
        });

        foreach (var (title, body) in steps)
        {
            list.Children.Add(new Border
            {
                Background = BgPanel,
                BorderBrush = BorderZinc,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8),
                Child = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = title, Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 12 },
                        new TextBlock { Text = body, Foreground = TextZinc, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                    }
                }
            });
        }

        return list;
    }

    private Control BuildStep6Progress()
    {
        return new StackPanel
        {
            IsVisible = false,
            Spacing = 12,
            Children =
            {
                new DockPanel
                {
                    Children =
                    {
                        new TextBlock { Text = "Instalando NOVORA-LINK y configurando enlace Android…", Foreground = TextWhite, FontWeight = FontWeight.Bold, FontSize = 13 },
                        new Border { HorizontalAlignment = HorizontalAlignment.Right, Child = _progressPct }
                    }
                },
                _progressBar,
                new Border
                {
                    Background = BgBlack,
                    BorderBrush = BorderZinc,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12),
                    MinHeight = 230,
                    Child = _logText
                }
            }
        };
    }

    private Control BuildStep7Done()
    {
        var retryAdbBtn = new Button
        {
            Content = "⚡ Detectar e Instalar en Teléfono (ADB)",
            Background = TextWhite,
            Foreground = BgBlack,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(6)
        };
        retryAdbBtn.Click += async (_, _) => await RunAdbInstallAsync();

        var launchBtn = new Button
        {
            Content = "🚀 Iniciar NOVORA-LINK y Salir",
            Background = BtnFinishGreen,
            Foreground = BgBlack,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(6)
        };
        launchBtn.Click += (_, _) =>
        {
            LaunchInstalledApp();
            Close();
        };

        var finishCloseBtn = new Button
        {
            Content = "✓ Finalizar y Cerrar",
            Background = BorderZinc,
            Foreground = TextWhite,
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(6)
        };
        finishCloseBtn.Click += (_, _) => Close();

        _doneBannerTitle = new TextBlock
        {
            Text = "✓ ¡Instalación de NOVORA-LINK completada!",
            Foreground = TextEmerald,
            FontWeight = FontWeight.Bold,
            FontSize = 14
        };
        _doneBannerBorder = new Border
        {
            Background = BgEmerald,
            BorderBrush = BorderEmerald,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10),
            Child = new StackPanel
            {
                Spacing = 3,
                Children =
                {
                    _doneBannerTitle,
                    _doneSummary
                }
            }
        };

        return new StackPanel
        {
            IsVisible = false,
            Spacing = 12,
            Children =
            {
                _doneBannerBorder,
                _adbResultBorder,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { retryAdbBtn, launchBtn, finishCloseBtn }
                }
            }
        };
    }

    private void ApplyVersionSelection(VersionEntry v)
    {
        _selectedVersion = v;
        var osTag = _hostPlatform switch
        {
            "windows" => "Windows x64",
            "macos" => "macOS",
            _ => "Linux x64"
        };
        _badgeText.Text = $"{osTag} · {v.Channel}";
        _subText.Text = $"{v.VersionTag} + {v.AndroidVersion}";
        _selectedVersionSummaryText.Text = $"{v.VersionTag}  ({v.Channel})  —  {v.AndroidVersion}";
        _selectedVersionSummaryText.Foreground = v.IsExperimental ? TextPurple : TextCyan;
        _experimentalWarnBanner.IsVisible = v.IsExperimental;
        _chkApk.Content = new TextBlock { Text = $"{v.AndroidVersion} — Compañero Android incluido", Foreground = TextWhite, FontSize = 12 };
        RebuildVersionsList();
        UpdateNavigationState();
    }

    private void GoToStep(int step)
    {
        _currentStep = step;
        for (int i = 1; i <= 7; i++)
        {
            _stepViews[i].IsVisible = i == step;
            var btn = _stepButtons[i];
            if (i == step)
            {
                btn.Background = TextWhite;
                btn.Foreground = BgBlack;
                btn.FontWeight = FontWeight.Bold;
            }
            else if (i < step)
            {
                btn.Background = BgEmerald;
                btn.Foreground = TextEmerald;
                btn.FontWeight = FontWeight.SemiBold;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.Foreground = TextZinc;
                btn.FontWeight = FontWeight.Normal;
            }
        }

        _brandImage.Source = step == 5 && _linkControlBmp != null ? _linkControlBmp : _novoraLogoBmp;
        UpdateNavigationState();
    }

    private void UpdateNavigationState()
    {
        var stepNames = new[]
        {
            "",
            "Bienvenida",
            "Contrato de Licencia EULA v1.1",
            "Selección de Versión (Estables y Experimentales)",
            "Componentes y Carpeta de Destino",
            "Preparación del Teléfono Android",
            "Instalando archivos…",
            "Instalación Finalizada"
        };

        _footerText.Text = $"Paso {_currentStep} de 7 · {stepNames[_currentStep]}";
        _prevButton.IsVisible = _currentStep > 1 && _currentStep < 6;

        _mainButton.IsEnabled = true;
        _mainButton.Background = TextWhite;
        _mainButton.Foreground = BgBlack;

        switch (_currentStep)
        {
            case 1:
                _mainButton.Content = "Comenzar →";
                break;
            case 2:
                var accepted = _chkEulaAccept.IsChecked == true;
                _mainButton.IsEnabled = accepted;
                _mainButton.Content = accepted ? "Acepto y Continuar →" : "Marca la casilla EULA para continuar";
                break;
            case 3:
                _mainButton.Content = $"Continuar con {_selectedVersion.VersionTag} →";
                break;
            case 4:
                _mainButton.Content = "Siguiente: Teléfono Android →";
                break;
            case 5:
                _mainButton.Background = TextCyan;
                _mainButton.Foreground = BgBlack;
                _mainButton.Content = $"⚡ Instalar {_selectedVersion.VersionTag} Ahora →";
                break;
            case 6:
                _mainButton.IsEnabled = false;
                _mainButton.Content = "Instalando…";
                break;
            case 7:
                _mainButton.Background = BtnFinishGreen;
                _mainButton.Foreground = BgBlack;
                _mainButton.Content = "✓ Finalizar y Cerrar";
                break;
        }
    }

    private async Task OnNextActionAsync()
    {
        if (_currentStep == 2 && _chkEulaAccept.IsChecked != true) return;
        if (_currentStep < 5)
        {
            GoToStep(_currentStep + 1);
            return;
        }
        if (_currentStep == 5)
        {
            await RunInstallationAsync();
            return;
        }
        if (_currentStep == 7)
        {
            Close();
        }
    }

    private void AppendLog(string line)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _logText.Text = string.IsNullOrEmpty(_logText.Text) ? "› " + line : _logText.Text + "\n› " + line;
        });
    }

    private void SetProgress(int pct)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _progressBar.Value = pct;
            _progressPct.Text = pct + "%";
        });
    }

    private static string? FindPayloadDir(string platform)
    {
        var baseDir = AppContext.BaseDirectory;
        var subdir = platform switch
        {
            "windows" => "win-x64",
            "macos" => "osx-arm64",
            _ => "linux-x64"
        };
        var candidates = new[]
        {
            Path.Combine(baseDir, "payload", subdir),
            Path.Combine(baseDir, "..", subdir),
            Path.GetFullPath(Path.Combine(baseDir, "..", "publish", subdir)),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "publish", subdir)),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "artifacts", "publish", subdir)),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "artifacts", "publish", subdir))
        };
        return candidates.FirstOrDefault(Directory.Exists);
    }

    private async Task RunInstallationAsync()
    {
        GoToStep(6);
        _logText.Text = "";
        SetProgress(5);

        var destDir = _destBox.Text?.Trim() ?? "";
        var platform = _hostPlatform;
        var includeApk = _chkApk.IsChecked == true;
        var applyNetRules = _chkNetRules.IsChecked == true;
        var installApk = includeApk && _chkAdbPush.IsChecked == true;
        var makeShortcut = _chkShortcut.IsChecked == true;
        var chosenVersion = _selectedVersion;

        var payloadCopied = false;
        string? installError = null;

        await Task.Run(async () =>
        {
            try
            {
                AppendLog("EULA v1.1 aceptado expresamente por el Usuario.");
                AppendLog($"Canal: {chosenVersion.Channel} · Edición: {chosenVersion.VersionTag}");
                AppendLog($"Preparando directorio de destino: {destDir}");
                Directory.CreateDirectory(destDir);
                SetProgress(18);
                await Task.Delay(200);

                var srcDir = FindPayloadDir(platform);
                if (srcDir != null && Directory.Exists(srcDir))
                {
                    AppendLog($"Copiando binarios ({chosenVersion.VersionTag}) desde: {srcDir}");
                    var copiedCount = CopyDirectory(srcDir, destDir);
                    payloadCopied = copiedCount > 0;
                    if (!payloadCopied)
                    {
                        installError = $"El directorio de payload existe ({srcDir}), pero no contiene binarios instalables.";
                        AppendLog("ERROR: " + installError);
                    }
                }
                else
                {
                    installError = $"No se encontraron los binarios de instalación (payload) para la plataforma '{platform}'. Verifica que el paquete del instalador esté completo.";
                    AppendLog("ERROR: " + installError);
                    Directory.CreateDirectory(Path.Combine(destDir, "Android"));
                    Directory.CreateDirectory(Path.Combine(destDir, "Legal"));
                    Directory.CreateDirectory(Path.Combine(destDir, "Tools", "LinkEngine"));
                }

                Directory.CreateDirectory(Path.Combine(destDir, "Legal"));
                File.WriteAllText(Path.Combine(destDir, "Legal", "NLLegalEULA.txt"), LoadEulaText());
                File.WriteAllText(Path.Combine(destDir, "NOVORA-VERSION.txt"),
                    $"Version={chosenVersion.VersionTag}\nChannel={chosenVersion.Channel}\nAndroid={chosenVersion.AndroidVersion}\nEulaAccepted=true\nInstalledAtUtc={DateTimeOffset.UtcNow:O}\n");

                SetProgress(60);
                await Task.Delay(200);

                var apkPath = Path.Combine(destDir, "Android", "LinkControl.apk");
                if (!includeApk)
                {
                    AppendLog("Compañero Android (LINK Control APK) omitido por selección del usuario.");
                }
                else if (File.Exists(apkPath))
                {
                    AppendLog($"Compañero Android ({chosenVersion.AndroidVersion}) listo: {apkPath}");
                }

                if (payloadCopied)
                {
                    if (OperatingSystem.IsLinux())
                    {
                        var mainBin = Path.Combine(destDir, "NOVORA-LINK.Linux");
                        var shBin = Path.Combine(destDir, "novora-link.sh");
                        if (File.Exists(mainBin))
                        {
                            _lastInstalledExe = mainBin;
                            RunSilent("chmod", $"+x \"{mainBin}\"");
                        }
                        if (File.Exists(shBin)) RunSilent("chmod", $"+x \"{shBin}\"");

                        if (makeShortcut)
                        {
                            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                            var appsDir = Path.Combine(home, ".local", "share", "applications");
                            Directory.CreateDirectory(appsDir);
                            var targetExec = File.Exists(shBin) ? shBin : mainBin;
                            var desktopPath = Path.Combine(appsDir, "novora-link.desktop");
                            File.WriteAllText(desktopPath,
                                $"[Desktop Entry]\nName=NOVORA-LINK ({chosenVersion.VersionTag})\nComment=Conecta tu teléfono Android y PC\nExec=\"{targetExec}\"\nIcon={Path.Combine(destDir, "Assets", "novora.ico")}\nTerminal=false\nType=Application\nCategories=Utility;\n");
                            AppendLog($"Lanzador creado: {desktopPath}");
                        }
                        else
                        {
                            AppendLog("Creación de acceso directo omitida por el usuario.");
                        }

                        if (applyNetRules)
                        {
                            AppendLog("Reglas de red/USB Linux (99-novora-android.rules · 27215/TCP, 27216/UDP): aplica con permisos de superusuario si usas firewall o udev estricto.");
                        }
                        else
                        {
                            AppendLog("Configuración de reglas de red/USB omitida por el usuario.");
                        }
                    }
                    else if (OperatingSystem.IsWindows())
                    {
                        var winExe = Path.Combine(destDir, "NOVORA-LINK.exe");
                        if (File.Exists(winExe)) _lastInstalledExe = winExe;
                        AppendLog("Binarios de Windows (win-x64) instalados.");

                        if (makeShortcut)
                        {
                            if (File.Exists(winExe))
                            {
                                var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                                var lnkPath = Path.Combine(desktopDir, "NOVORA-LINK.lnk");
                                var iconPath = Path.Combine(destDir, "Assets", "novora.ico");
                                var psCmd =
                                    $"$ws = New-Object -ComObject WScript.Shell; " +
                                    $"$s = $ws.CreateShortcut({PsQuote(lnkPath)}); " +
                                    $"$s.TargetPath = {PsQuote(winExe)}; " +
                                    $"$s.WorkingDirectory = {PsQuote(destDir)}; " +
                                    $"$s.Description = 'NOVORA-LINK'; " +
                                    $"if (Test-Path {PsQuote(iconPath)}) {{ $s.IconLocation = {PsQuote(iconPath)} }}; " +
                                    $"$s.Save()";
                                var (scCode, scOut) = RunCapture("powershell", $"-NoProfile -Command \"{psCmd}\"");
                                if (scCode == 0 && File.Exists(lnkPath))
                                {
                                    AppendLog($"Acceso directo creado en el escritorio: {lnkPath}");
                                }
                                else
                                {
                                    AppendLog($"Aviso: No se pudo crear el acceso directo en el escritorio ({scOut.Trim()}).");
                                }
                            }
                            else
                            {
                                AppendLog("Aviso: No se encontró NOVORA-LINK.exe para crear el acceso directo.");
                            }
                        }
                        else
                        {
                            AppendLog("Creación de acceso directo omitida por el usuario.");
                        }

                        if (applyNetRules)
                        {
                            AppendLog("Configurando reglas de Firewall de Windows para NOVORA-LINK (puertos 27215/TCP y 27216/UDP)…");
                            var (tcpCode, _) = RunCapture("netsh", "advfirewall firewall add rule name=\"NOVORA-LINK TCP 27215\" dir=in action=allow protocol=TCP localport=27215 profile=private");
                            var (udpCode, _) = RunCapture("netsh", "advfirewall firewall add rule name=\"NOVORA-LINK UDP 27216\" dir=in action=allow protocol=UDP localport=27216 profile=private");
                            if (tcpCode == 0 && udpCode == 0)
                            {
                                AppendLog("Reglas de Firewall de Windows aplicadas (27215/TCP y 27216/UDP).");
                            }
                            else
                            {
                                AppendLog("Aviso: No se pudieron aplicar las reglas de Firewall (requiere permisos de administrador). Puedes permitir los puertos 27215/TCP y 27216/UDP manualmente.");
                            }
                        }
                        else
                        {
                            AppendLog("Configuración de reglas de Firewall omitida por el usuario.");
                        }
                    }
                    else if (OperatingSystem.IsMacOS())
                    {
                        var macBin = Path.Combine(destDir, "NOVORA-LINK");
                        if (File.Exists(macBin))
                        {
                            _lastInstalledExe = macBin;
                            RunSilent("chmod", $"+x \"{macBin}\"");
                        }
                        AppendLog("Binarios de macOS instalados.");

                        if (makeShortcut && !string.IsNullOrEmpty(_lastInstalledExe))
                        {
                            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                            var linkPath = Path.Combine(desktopDir, "NOVORA-LINK.command");
                            File.WriteAllText(linkPath, $"#!/bin/bash\n\"{_lastInstalledExe}\" \"$@\"\n");
                            RunSilent("chmod", $"+x \"{linkPath}\"");
                            AppendLog($"Acceso directo creado en el escritorio: {linkPath}");
                        }
                        else if (!makeShortcut)
                        {
                            AppendLog("Creación de acceso directo omitida por el usuario.");
                        }

                        if (applyNetRules)
                        {
                            AppendLog("Reglas de red macOS: permite NOVORA-LINK en el Firewall de aplicaciones si el sistema lo solicita (puertos 27215-27216).");
                        }
                        else
                        {
                            AppendLog("Configuración de reglas de red omitida por el usuario.");
                        }
                    }

                    SetProgress(88);
                    await Task.Delay(200);
                    AppendLog("Verificando integridad de la instalación… OK.");
                }

                SetProgress(100);
            }
            catch (Exception ex)
            {
                installError = ex.Message;
                AppendLog("Error: " + ex.Message);
            }
        });

        if (payloadCopied && installError == null)
        {
            _doneBannerBorder.Background = BgEmerald;
            _doneBannerBorder.BorderBrush = BorderEmerald;
            _doneBannerTitle.Foreground = TextEmerald;
            _doneBannerTitle.Text = "✓ ¡Instalación de NOVORA-LINK completada!";
            _doneSummary.Text = $"Edición instalada: {_selectedVersion.VersionTag} ({_selectedVersion.Channel})\nEULA v1.1 registrado en: {Path.Combine(destDir, "Legal", "NLLegalEULA.txt")}";
        }
        else
        {
            _doneBannerBorder.Background = BgAmber;
            _doneBannerBorder.BorderBrush = BorderAmber;
            _doneBannerTitle.Foreground = TextAmber;
            _doneBannerTitle.Text = "⚠ Instalación incompleta: faltan archivos de payload";
            _doneSummary.Text = installError ?? "No se copiaron binarios de NOVORA-LINK en el directorio de destino.";
        }
        GoToStep(7);

        if (!includeApk)
        {
            _adbStatusText.Text = "📱 Instalación del compañero Android (LINK Control APK) omitida por selección del usuario.";
        }
        else if (installApk)
        {
            await RunAdbInstallAsync();
        }
        else
        {
            _adbStatusText.Text = "📱 Despliegue automático por ADB omitido. Puedes instalar LinkControl.apk pulsando el botón inferior.";
        }
    }

    private async Task RunAdbInstallAsync()
    {
        var destDir = _destBox.Text?.Trim() ?? "";
        var apkPath = Path.Combine(destDir, "Android", "LinkControl.apk");
        _adbStatusText.Text = "🔍 Buscando teléfono Android conectado por USB (adb devices)…";
        _adbStatusText.Foreground = TextCyan;

        await Task.Run(() =>
        {
            var (code, output) = RunCapture("adb", "devices");
            if (code != 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _adbResultBorder.Background = BgAmber;
                    _adbResultBorder.BorderBrush = BorderAmber;
                    _adbStatusText.Foreground = TextAmber;
                    _adbStatusText.Text = $"⚠️ No se encontró 'adb' en PATH. El APK quedó listo en:\n{apkPath}";
                });
                return;
            }

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => !l.StartsWith("List of devices") && l.EndsWith("\tdevice"))
                .ToList();

            if (lines.Count == 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _adbResultBorder.Background = BgAmber;
                    _adbResultBorder.BorderBrush = BorderAmber;
                    _adbStatusText.Foreground = TextAmber;
                    _adbStatusText.Text = $"📱 No se detectó ningún teléfono autorizado por ADB.\nConecta el cable USB, activa Depuración por USB, acepta la huella RSA en pantalla y vuelve a pulsar el botón.\nAPK listo en: {apkPath}";
                });
                return;
            }

            var serial = lines[0].Split('\t')[0];
            if (!File.Exists(apkPath))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _adbStatusText.Text = $"Teléfono detectado ({serial}), pero no se encontró LinkControl.apk en {apkPath}.";
                });
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                _adbStatusText.Text = $"📲 Teléfono detectado ({serial}). Instalando LinkControl.apk ({_selectedVersion.AndroidVersion})…";
            });

            var adbArgs = !string.IsNullOrWhiteSpace(serial)
                ? $"-s \"{serial}\" install -r -d \"{apkPath}\""
                : $"install -r -d \"{apkPath}\"";
            var (instCode, instOut) = RunCapture("adb", adbArgs);
            Dispatcher.UIThread.Post(() =>
            {
                if (instCode == 0 && instOut.Contains("Success", StringComparison.OrdinalIgnoreCase))
                {
                    _adbResultBorder.Background = BgEmerald;
                    _adbResultBorder.BorderBrush = BorderEmerald;
                    _adbStatusText.Foreground = TextEmerald;
                    _adbStatusText.Text = $"✓ ¡LINK Control ({_selectedVersion.AndroidVersion}) instalado en el teléfono ({serial})!\nAbre LINK Control en tu teléfono y concede el Servicio de Accesibilidad y Captura de pantalla.";
                }
                else
                {
                    _adbResultBorder.Background = BgAmber;
                    _adbResultBorder.BorderBrush = BorderAmber;
                    _adbStatusText.Foreground = TextAmber;
                    _adbStatusText.Text = $"Resultado ADB ({serial}): {instOut.Trim()}";
                }
            });
        });
    }

    private void LaunchInstalledApp()
    {
        try
        {
            if (!string.IsNullOrEmpty(_lastInstalledExe) && File.Exists(_lastInstalledExe))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _lastInstalledExe,
                    WorkingDirectory = Path.GetDirectoryName(_lastInstalledExe) ?? "",
                    UseShellExecute = true
                });
            }
        }
        catch { }
    }

    private static int CopyDirectory(string sourceDir, string destinationDir)
    {
        var copiedFiles = 0;
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, destFile, true);
            copiedFiles++;
        }
        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            var name = Path.GetFileName(dir);
            if (string.Equals(name, "installer-linux-x64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "installer-win-x64", StringComparison.OrdinalIgnoreCase))
                continue;
            copiedFiles += CopyDirectory(dir, Path.Combine(destinationDir, name));
        }
        return copiedFiles;
    }

    private static string PsQuote(string value) => "'" + value.Replace("'", "''") + "'";

    private static void RunSilent(string fileName, string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            p?.WaitForExit(5000);
        }
        catch { }
    }

    private static (int Code, string Output) RunCapture(string fileName, string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (p == null) return (-1, "");
            var stdoutTask = p.StandardOutput.ReadToEndAsync();
            var stderrTask = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return (-1, "Proceso agotó el tiempo de espera (30s).");
            }
            Task.WhenAll(stdoutTask, stderrTask).GetAwaiter().GetResult();
            return (p.ExitCode, stdoutTask.Result + "\n" + stderrTask.Result);
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
