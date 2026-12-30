using NOVORA.Model;
using NOVORA.VisionEngine.Exchange;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;
using WpfColor = System.Windows.Media.Color;
using WpfControl = System.Windows.Controls.Control;
using WpfCursors = System.Windows.Input.Cursors;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace NOVORA.VisionEngine.Renderer;

/// <summary>
/// Ventana dedicada de presentación de VisionEngine.
///
/// Usa SetWindowPos con coordenadas físicas de Win32 para no mezclar
/// píxeles de Screen.Bounds con DIPs de WPF.
///
/// También propaga Drag & Drop desde VERendererHost hacia
/// NLUIWindowMain.VisionEngineVE.
///
/// Importante:
/// SetWindowPos se mantiene mediante DllImport.
/// Esta llamada sólo participa al posicionar la ventana y
/// no forma parte del hot-path de video/render de VisionEngine.
/// </summary>
public sealed class VERendererWindow : System.Windows.Window
{
    // ============================================================
    // WIN32 CONSTANTS
    // ============================================================

    private const uint SwpNoZOrderVE =
        0x0004;

    private const uint SwpNoActivateVE =
        0x0010;

    private const uint SwpFrameChangedVE =
        0x0020;

    private const uint SwpShowWindowVE =
        0x0040;

    private const uint SwpNoOwnerZOrderVE =
        0x0200;

    // ============================================================
    // HOVER BAR CONSTANTS
    // ============================================================

    private const double HoverBarCompactHeightVE = 8d;
    private const double HoverBarExpandedHeightVE = 40d;
    private const int HoverBarAnimationMsVE = 160;
    private const int HoverBarFadeInMsVE = 140;
    private const int HoverBarFadeOutMsVE = 100;
    private const int HoverBarCollapseDelayMsVE = 180;

    public const int AndroidKeycodeHomeVE = 3;
    public const int AndroidKeycodeBackVE = 4;
    public const int AndroidKeycodeAppSwitchVE = 187;

    private static readonly WpfSolidColorBrush BarBackgroundBrushVE =
        CreateFrozenBrushVE(0x0F, 0x17, 0x2A);

    private static readonly WpfSolidColorBrush BarBorderBrushVE =
        CreateFrozenBrushVE(0x1E, 0x29, 0x3B);

    private static readonly WpfSolidColorBrush HandlePillBrushVE =
        CreateFrozenBrushVE(0x64, 0x74, 0x8B);

    private static readonly WpfSolidColorBrush PrimaryTextBrushVE =
        CreateFrozenBrushVE(0xF8, 0xFA, 0xFC);

    private static readonly WpfSolidColorBrush SecondaryTextBrushVE =
        CreateFrozenBrushVE(0x94, 0xA3, 0xB8);

    private static readonly WpfSolidColorBrush MutedSeparatorBrushVE =
        CreateFrozenBrushVE(0x47, 0x55, 0x69);

    private static readonly WpfSolidColorBrush ButtonBackgroundBrushVE =
        CreateFrozenBrushVE(0x1E, 0x29, 0x3B);

    private static readonly WpfSolidColorBrush ButtonBorderBrushVE =
        CreateFrozenBrushVE(0x33, 0x41, 0x55);

    private static readonly WpfSolidColorBrush ButtonHoverBrushVE =
        CreateFrozenBrushVE(0x33, 0x41, 0x55);

    private static readonly WpfSolidColorBrush ButtonPressedBrushVE =
        CreateFrozenBrushVE(0x47, 0x55, 0x69);

    private static readonly WpfSolidColorBrush CloseHoverBrushVE =
        CreateFrozenBrushVE(0xDC, 0x26, 0x26);

    private static readonly WpfSolidColorBrush ClosePressedBrushVE =
        CreateFrozenBrushVE(0xB9, 0x1C, 0x1C);

    private static readonly WpfSolidColorBrush RecordingActiveBrushVE =
        CreateFrozenBrushVE(0xEF, 0x44, 0x44);

    private static readonly WpfSolidColorBrush RecordingActiveBorderBrushVE =
        CreateFrozenBrushVE(0xF8, 0x71, 0x71);

    private static readonly WpfSolidColorBrush RecordingActiveBackgroundBrushVE =
        CreateFrozenBrushVE(0x7F, 0x1D, 0x1D);

    private static readonly WpfSolidColorBrush AudioMutedBackgroundBrushVE =
        CreateFrozenBrushVE(0x78, 0x35, 0x0F);

    private static readonly WpfSolidColorBrush AudioMutedBorderBrushVE =
        CreateFrozenBrushVE(0xF5, 0x9E, 0x0B);

    // ============================================================
    // STATE
    // ============================================================

    private readonly NLModelMonitorInfo _monitorVE;
    private readonly bool _fullscreenVE;
    private readonly bool _maximizedVE;

    private readonly Border _topBarVE;
    private readonly Border _topHandlePillVE;
    private readonly Grid _topExpandedContentVE;
    private readonly Border _recordingIndicatorDotVE;
    private readonly TextBlock _overlayStatusTextVE;
    private readonly WpfButton _audioMuteButtonVE;
    private readonly WpfButton _captureButtonVE;
    private readonly WpfButton _recordButtonVE;
    private readonly WpfButton _fullscreenButtonVE;
    private readonly WpfButton _closeButtonVE;

    private readonly Border _bottomBarVE;
    private readonly Border _bottomHandlePillVE;
    private readonly Grid _bottomExpandedContentVE;
    private readonly WpfButton _navBackButtonVE;
    private readonly WpfButton _navHomeButtonVE;
    private readonly WpfButton _navRecentsButtonVE;
    private readonly TextBlock _videoInfoTextVE;

    private readonly DispatcherTimer _topCollapseTimerVE;
    private readonly DispatcherTimer _bottomCollapseTimerVE;

    private bool _topExpandedVE;
    private bool _bottomExpandedVE;
    private int _topAnimEpochVE;
    private int _bottomAnimEpochVE;

    private int _targetLeftVE;
    private int _targetTopVE;
    private int _targetWidthVE;
    private int _targetHeightVE;

    private bool _allowCloseVE;

    // ============================================================
    // WIN32
    // ============================================================

    [DllImport(
        "user32.dll",
        SetLastError = true,
        ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    // ============================================================
    // CONSTRUCTOR
    // ============================================================

    public VERendererWindow(
        NLModelMonitorInfo monitor,
        bool fullscreen,
        bool maximized = false)
    {
        ArgumentNullException.ThrowIfNull(
            monitor);

        _monitorVE =
            monitor;

        _fullscreenVE =
            fullscreen;

        _maximizedVE =
            !fullscreen && maximized;

        HostVE =
            new VERendererHost
            {
                HorizontalAlignment =
                    System.Windows.HorizontalAlignment.Stretch,

                VerticalAlignment =
                    System.Windows.VerticalAlignment.Stretch
            };

        // ========================================================
        // HOVER BARS & 3-ROW LAYOUT (AIRSPACE-SAFE)
        // ========================================================

        Style actionButtonStyle =
            CreateBarButtonStyleVE(
                ButtonHoverBrushVE,
                ButtonPressedBrushVE);

        Style closeButtonStyle =
            CreateBarButtonStyleVE(
                CloseHoverBrushVE,
                ClosePressedBrushVE);

        // --- Row 0: Top Hover Bar ---
        _topHandlePillVE =
            CreateHandlePillVE();

        _recordingIndicatorDotVE =
            new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = RecordingActiveBrushVE,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };

        _overlayStatusTextVE =
            new TextBlock
            {
                Text = "Conectado",
                FontSize = 11.5,
                Foreground = SecondaryTextBrushVE,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

        StackPanel topLeftPanel =
            new()
            {
                Orientation = WpfOrientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

        topLeftPanel.Children.Add(
            new TextBlock
            {
                Text = "VisionEngine",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = PrimaryTextBrushVE,
                VerticalAlignment = VerticalAlignment.Center
            });

        topLeftPanel.Children.Add(
            new TextBlock
            {
                Text = "·",
                FontSize = 12,
                Foreground = MutedSeparatorBrushVE,
                Margin = new Thickness(8, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

        topLeftPanel.Children.Add(_recordingIndicatorDotVE);
        topLeftPanel.Children.Add(_overlayStatusTextVE);

        _audioMuteButtonVE =
            CreateBarButtonVE(
                "🔊 Audio",
                "Silenciar o activar audio de VisionEngine",
                actionButtonStyle);

        _captureButtonVE =
            CreateBarButtonVE(
                "📷 Captura",
                "Guardar captura de pantalla",
                actionButtonStyle);

        _recordButtonVE =
            CreateBarButtonVE(
                "● Grabar",
                "Iniciar o detener grabación",
                actionButtonStyle);

        _fullscreenButtonVE =
            CreateBarButtonVE(
                _fullscreenVE ? "❐ Ventana" : "⛶ Completa",
                _fullscreenVE ? "Salir de pantalla completa" : "Activar pantalla completa",
                actionButtonStyle);

        _closeButtonVE =
            CreateBarButtonVE(
                "✕",
                "Cerrar VisionEngine",
                closeButtonStyle,
                padding: new Thickness(10, 3, 10, 3));

        StackPanel topRightPanel =
            new()
            {
                Orientation = WpfOrientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = WpfHorizontalAlignment.Right
            };

        topRightPanel.Children.Add(_audioMuteButtonVE);
        topRightPanel.Children.Add(_captureButtonVE);
        topRightPanel.Children.Add(_recordButtonVE);
        topRightPanel.Children.Add(_fullscreenButtonVE);
        topRightPanel.Children.Add(_closeButtonVE);

        _topExpandedContentVE =
            new Grid
            {
                Margin = new Thickness(12, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Opacity = 0d
            };

        _topExpandedContentVE.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });

        _topExpandedContentVE.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        Grid.SetColumn(topLeftPanel, 0);
        Grid.SetColumn(topRightPanel, 1);
        _topExpandedContentVE.Children.Add(topLeftPanel);
        _topExpandedContentVE.Children.Add(topRightPanel);

        Grid topBarInnerGrid = new();
        topBarInnerGrid.Children.Add(_topHandlePillVE);
        topBarInnerGrid.Children.Add(_topExpandedContentVE);

        _topBarVE =
            new Border
            {
                Height = HoverBarCompactHeightVE,
                Background = BarBackgroundBrushVE,
                BorderBrush = BarBorderBrushVE,
                BorderThickness = new Thickness(0, 0, 0, 1),
                ClipToBounds = true,
                Child = topBarInnerGrid
            };

        // --- Row 2: Bottom Hover Bar ---
        _bottomHandlePillVE =
            CreateHandlePillVE();

        _navBackButtonVE =
            CreateBarButtonVE(
                "◀ Atrás",
                "Atrás (Android)",
                actionButtonStyle,
                margin: new Thickness(3, 0, 3, 0),
                padding: new Thickness(10, 3, 10, 3));

        _navHomeButtonVE =
            CreateBarButtonVE(
                "● Inicio",
                "Inicio (Android)",
                actionButtonStyle,
                margin: new Thickness(3, 0, 3, 0),
                padding: new Thickness(10, 3, 10, 3));

        _navRecentsButtonVE =
            CreateBarButtonVE(
                "■ Recientes",
                "Aplicaciones recientes (Android)",
                actionButtonStyle,
                margin: new Thickness(3, 0, 3, 0),
                padding: new Thickness(10, 3, 10, 3));

        StackPanel bottomNavPanel =
            new()
            {
                Orientation = WpfOrientation.Horizontal,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

        bottomNavPanel.Children.Add(_navBackButtonVE);
        bottomNavPanel.Children.Add(_navHomeButtonVE);
        bottomNavPanel.Children.Add(_navRecentsButtonVE);

        _videoInfoTextVE =
            new TextBlock
            {
                Text = string.Empty,
                FontSize = 11,
                Foreground = SecondaryTextBrushVE,
                HorizontalAlignment = WpfHorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(12, 0, 0, 0)
            };

        _bottomExpandedContentVE =
            new Grid
            {
                Margin = new Thickness(12, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Opacity = 0d
            };

        _bottomExpandedContentVE.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });

        _bottomExpandedContentVE.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        _bottomExpandedContentVE.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });

        Grid.SetColumn(bottomNavPanel, 1);
        Grid.SetColumn(_videoInfoTextVE, 2);
        _bottomExpandedContentVE.Children.Add(bottomNavPanel);
        _bottomExpandedContentVE.Children.Add(_videoInfoTextVE);

        Grid bottomBarInnerGrid = new();
        bottomBarInnerGrid.Children.Add(_bottomHandlePillVE);
        bottomBarInnerGrid.Children.Add(_bottomExpandedContentVE);

        _bottomBarVE =
            new Border
            {
                Height = HoverBarCompactHeightVE,
                Background = BarBackgroundBrushVE,
                BorderBrush = BarBorderBrushVE,
                BorderThickness = new Thickness(0, 1, 0, 0),
                ClipToBounds = true,
                Child = bottomBarInnerGrid
            };

        // --- Root 3-row Grid (Auto, *, Auto) ---
        Grid rootGrid =
            new()
            {
                Background = WpfBrushes.Black
            };

        rootGrid.RowDefinitions.Add(
            new RowDefinition
            {
                Height = GridLength.Auto
            });

        rootGrid.RowDefinitions.Add(
            new RowDefinition
            {
                Height = new GridLength(1, GridUnitType.Star)
            });

        rootGrid.RowDefinitions.Add(
            new RowDefinition
            {
                Height = GridLength.Auto
            });

        Grid.SetRow(_topBarVE, 0);
        Grid.SetRow(HostVE, 1);
        Grid.SetRow(_bottomBarVE, 2);

        rootGrid.Children.Add(_topBarVE);
        rootGrid.Children.Add(HostVE);
        rootGrid.Children.Add(_bottomBarVE);

        // --- Anti-flicker collapse timers ---
        _topCollapseTimerVE =
            new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(HoverBarCollapseDelayMsVE)
            };

        _bottomCollapseTimerVE =
            new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(HoverBarCollapseDelayMsVE)
            };

        _topCollapseTimerVE.Tick += TopCollapseTimerVE_Tick;
        _bottomCollapseTimerVE.Tick += BottomCollapseTimerVE_Tick;

        _topBarVE.MouseEnter += TopBarVE_MouseEnter;
        _topBarVE.MouseLeave += TopBarVE_MouseLeave;
        _bottomBarVE.MouseEnter += BottomBarVE_MouseEnter;
        _bottomBarVE.MouseLeave += BottomBarVE_MouseLeave;

        _audioMuteButtonVE.Click += AudioMuteButtonVE_Click;
        _captureButtonVE.Click += CaptureButtonVE_Click;
        _recordButtonVE.Click += RecordButtonVE_Click;
        _fullscreenButtonVE.Click += FullscreenButtonVE_Click;
        _closeButtonVE.Click += CloseButtonVE_Click;

        _navBackButtonVE.Click += NavBackButtonVE_Click;
        _navHomeButtonVE.Click += NavHomeButtonVE_Click;
        _navRecentsButtonVE.Click += NavRecentsButtonVE_Click;

        // ========================================================
        // WINDOW
        // ========================================================

        Title =
            "NOVORA-LINK — VisionEngine";

        Background =
            WpfBrushes.Black;

        Content =
            rootGrid;

        ShowInTaskbar =
            true;

        WindowStartupLocation =
            System.Windows.WindowStartupLocation.Manual;

        SizeToContent =
            System.Windows.SizeToContent.Manual;

        WindowState =
            System.Windows.WindowState.Normal;

        // ========================================================
        // HOST INPUT
        // ========================================================

        HostVE.KeyDownVE +=
            HostVE_KeyDownVE;

        // ========================================================
        // HOST DRAG & DROP
        // ========================================================

        HostVE.FilesDroppedVE +=
            HostVE_FilesDroppedVE;

        HostVE.DragEnteredVE +=
            HostVE_DragEnteredVE;

        HostVE.DragEndedVE +=
            HostVE_DragEndedVE;

        // ========================================================
        // WINDOW EVENTS
        // ========================================================

        PreviewKeyDown +=
            WindowRendererVE_PreviewKeyDown;

        Closing +=
            WindowRendererVE_Closing;

        SourceInitialized +=
            WindowRendererVE_SourceInitialized;

        Loaded +=
            WindowRendererVE_Loaded;

        ConfigurePresentationVE();
    }

    // ============================================================
    // EVENTS
    // ============================================================

    public event EventHandler?
        CloseRequestedVE;

    public event EventHandler?
        ExitFullscreenRequestedVE;

    public event EventHandler?
        ToggleAudioMuteRequestedVE;

    public event EventHandler?
        CaptureRequestedVE;

    public event EventHandler?
        ToggleRecordingRequestedVE;

    public event EventHandler?
        ToggleFullscreenRequestedVE;

    public event EventHandler<int>?
        AndroidNavigationRequestedVE;

    /// <summary>
    /// Archivos/carpetas soltados directamente sobre
    /// la superficie de VisionEngine.
    /// </summary>
    public event EventHandler<VEExchangeFilesDroppedEventArgs>?
        FilesDroppedVE;

    /// <summary>
    /// Un Drag compatible entró a VisionEngine.
    /// </summary>
    public event EventHandler?
        DragEnteredVE;

    /// <summary>
    /// El Drag terminó o abandonó VisionEngine.
    /// </summary>
    public event EventHandler?
        DragEndedVE;

    // ============================================================
    // PROPERTIES
    // ============================================================

    public VERendererHost HostVE
    {
        get;
    }

    public bool IsFullscreenVE =>
        _fullscreenVE;

    public NLModelMonitorInfo MonitorVE =>
        _monitorVE;

    // ============================================================
    // OVERLAY STATE UPDATES
    // ============================================================

    public void SetOverlayStatusVE(
        string? status)
    {
        RunOnUiThreadVE(() =>
        {
            _overlayStatusTextVE.Text =
                string.IsNullOrWhiteSpace(status)
                    ? "Conectado"
                    : status.Trim();
        });
    }

    public void SetVideoInfoVE(
        string? info)
    {
        RunOnUiThreadVE(() =>
        {
            _videoInfoTextVE.Text =
                string.IsNullOrWhiteSpace(info)
                    ? string.Empty
                    : info.Trim();
        });
    }

    public void SetAudioMutedVE(
        bool muted,
        bool available = true)
    {
        RunOnUiThreadVE(() =>
        {
            _audioMuteButtonVE.IsEnabled = available;

            if (!available)
            {
                _audioMuteButtonVE.Content = "🔇 Sin audio";
                _audioMuteButtonVE.ToolTip = "Audio de VisionEngine no activo";
                _audioMuteButtonVE.Background = ButtonBackgroundBrushVE;
                _audioMuteButtonVE.BorderBrush = ButtonBorderBrushVE;
                return;
            }

            _audioMuteButtonVE.Content = muted ? "🔇 Silencio" : "🔊 Audio";
            _audioMuteButtonVE.ToolTip = muted ? "Activar audio" : "Silenciar audio";
            _audioMuteButtonVE.Background = muted ? AudioMutedBackgroundBrushVE : ButtonBackgroundBrushVE;
            _audioMuteButtonVE.BorderBrush = muted ? AudioMutedBorderBrushVE : ButtonBorderBrushVE;
        });
    }

    public void SetRecordingStateVE(
        bool recording,
        bool starting = false,
        bool canRecord = true)
    {
        RunOnUiThreadVE(() =>
        {
            bool active = recording || starting;
            _recordingIndicatorDotVE.Visibility =
                active ? Visibility.Visible : Visibility.Collapsed;

            _recordButtonVE.IsEnabled = active || canRecord;

            if (starting)
            {
                _recordButtonVE.Content = "● Iniciando…";
                _recordButtonVE.ToolTip = "Detener grabación";
                _recordButtonVE.Background = RecordingActiveBackgroundBrushVE;
                _recordButtonVE.BorderBrush = RecordingActiveBorderBrushVE;
            }
            else if (recording)
            {
                _recordButtonVE.Content = "■ Detener";
                _recordButtonVE.ToolTip = "Detener grabación";
                _recordButtonVE.Background = RecordingActiveBackgroundBrushVE;
                _recordButtonVE.BorderBrush = RecordingActiveBorderBrushVE;
            }
            else
            {
                _recordButtonVE.Content = "● Grabar";
                _recordButtonVE.ToolTip = canRecord
                    ? "Iniciar grabación (video y audio interno)"
                    : "Requiere H.264 y audio interno activo";
                _recordButtonVE.Background = ButtonBackgroundBrushVE;
                _recordButtonVE.BorderBrush = ButtonBorderBrushVE;
            }
        });
    }

    private void RunOnUiThreadVE(Action action)
    {
        if (Dispatcher.CheckAccess())
        {
            action();
            return;
        }

        if (!Dispatcher.HasShutdownStarted)
        {
            _ = Dispatcher.BeginInvoke(action);
        }
    }

    // ============================================================
    // HOVER BAR ANIMATION & HANDLERS
    // ============================================================

    private static WpfSolidColorBrush CreateFrozenBrushVE(byte r, byte g, byte b)
    {
        WpfSolidColorBrush brush = new(WpfColor.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Border CreateHandlePillVE()
        => new()
        {
            Width = 40,
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = HandlePillBrushVE,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

    private static Style CreateBarButtonStyleVE(
        WpfSolidColorBrush hoverBackground,
        WpfSolidColorBrush pressedBackground)
    {
        ControlTemplate template = new(typeof(WpfButton));

        FrameworkElementFactory borderFactory = new(typeof(Border));
        borderFactory.Name = "ButtonBorderVE";
        borderFactory.SetValue(
            Border.BackgroundProperty,
            new TemplateBindingExtension(WpfControl.BackgroundProperty));
        borderFactory.SetValue(
            Border.BorderBrushProperty,
            new TemplateBindingExtension(WpfControl.BorderBrushProperty));
        borderFactory.SetValue(
            Border.BorderThicknessProperty,
            new TemplateBindingExtension(WpfControl.BorderThicknessProperty));
        borderFactory.SetValue(
            Border.CornerRadiusProperty,
            new CornerRadius(5));
        borderFactory.SetValue(
            Border.PaddingProperty,
            new TemplateBindingExtension(WpfControl.PaddingProperty));

        FrameworkElementFactory presenterFactory = new(typeof(ContentPresenter));
        presenterFactory.SetValue(
            FrameworkElement.HorizontalAlignmentProperty,
            WpfHorizontalAlignment.Center);
        presenterFactory.SetValue(
            FrameworkElement.VerticalAlignmentProperty,
            VerticalAlignment.Center);

        borderFactory.AppendChild(presenterFactory);
        template.VisualTree = borderFactory;

        Trigger hoverTrigger = new()
        {
            Property = UIElement.IsMouseOverProperty,
            Value = true
        };
        hoverTrigger.Setters.Add(
            new Setter(Border.BackgroundProperty, hoverBackground, "ButtonBorderVE"));
        template.Triggers.Add(hoverTrigger);

        Trigger pressedTrigger = new()
        {
            Property = WpfButtonBase.IsPressedProperty,
            Value = true
        };
        pressedTrigger.Setters.Add(
            new Setter(Border.BackgroundProperty, pressedBackground, "ButtonBorderVE"));
        template.Triggers.Add(pressedTrigger);

        Trigger disabledTrigger = new()
        {
            Property = UIElement.IsEnabledProperty,
            Value = false
        };
        disabledTrigger.Setters.Add(
            new Setter(UIElement.OpacityProperty, 0.45d, "ButtonBorderVE"));
        template.Triggers.Add(disabledTrigger);

        Style style = new(typeof(WpfButton));
        style.Setters.Add(new Setter(WpfControl.TemplateProperty, template));
        return style;
    }

    private static WpfButton CreateBarButtonVE(
        string text,
        string tooltip,
        Style style,
        Thickness? margin = null,
        Thickness? padding = null)
        => new()
        {
            Content = text,
            ToolTip = tooltip,
            Style = style,
            Focusable = false,
            Cursor = WpfCursors.Hand,
            FontSize = 11.5,
            FontWeight = FontWeights.Medium,
            Foreground = PrimaryTextBrushVE,
            Background = ButtonBackgroundBrushVE,
            BorderBrush = ButtonBorderBrushVE,
            BorderThickness = new Thickness(1),
            Margin = margin ?? new Thickness(4, 0, 0, 0),
            Padding = padding ?? new Thickness(8, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center
        };

    private void TopBarVE_MouseEnter(
        object sender,
        System.Windows.Input.MouseEventArgs e)
    {
        _topCollapseTimerVE.Stop();
        SetHoverBarExpandedVE(
            isTopBar: true,
            expanded: true);
    }

    private void TopBarVE_MouseLeave(
        object sender,
        System.Windows.Input.MouseEventArgs e)
    {
        _topCollapseTimerVE.Stop();
        _topCollapseTimerVE.Start();
    }

    private void TopCollapseTimerVE_Tick(
        object? sender,
        EventArgs e)
    {
        _topCollapseTimerVE.Stop();
        if (_topBarVE.IsMouseOver)
        {
            return;
        }

        SetHoverBarExpandedVE(
            isTopBar: true,
            expanded: false);
    }

    private void BottomBarVE_MouseEnter(
        object sender,
        System.Windows.Input.MouseEventArgs e)
    {
        _bottomCollapseTimerVE.Stop();
        SetHoverBarExpandedVE(
            isTopBar: false,
            expanded: true);
    }

    private void BottomBarVE_MouseLeave(
        object sender,
        System.Windows.Input.MouseEventArgs e)
    {
        _bottomCollapseTimerVE.Stop();
        _bottomCollapseTimerVE.Start();
    }

    private void BottomCollapseTimerVE_Tick(
        object? sender,
        EventArgs e)
    {
        _bottomCollapseTimerVE.Stop();
        if (_bottomBarVE.IsMouseOver)
        {
            return;
        }

        SetHoverBarExpandedVE(
            isTopBar: false,
            expanded: false);
    }

    private void SetHoverBarExpandedVE(
        bool isTopBar,
        bool expanded)
    {
        Border bar = isTopBar ? _topBarVE : _bottomBarVE;
        Border handlePill = isTopBar ? _topHandlePillVE : _bottomHandlePillVE;
        Grid expandedContent = isTopBar ? _topExpandedContentVE : _bottomExpandedContentVE;

        if (isTopBar)
        {
            if (_topExpandedVE == expanded)
            {
                return;
            }

            _topExpandedVE = expanded;
        }
        else
        {
            if (_bottomExpandedVE == expanded)
            {
                return;
            }

            _bottomExpandedVE = expanded;
        }

        int currentEpoch =
            isTopBar
                ? ++_topAnimEpochVE
                : ++_bottomAnimEpochVE;

        DoubleAnimation heightAnimation =
            new()
            {
                To = expanded ? HoverBarExpandedHeightVE : HoverBarCompactHeightVE,
                Duration = new Duration(TimeSpan.FromMilliseconds(HoverBarAnimationMsVE)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };

        if (expanded)
        {
            handlePill.Visibility = Visibility.Collapsed;
            expandedContent.Visibility = Visibility.Visible;

            DoubleAnimation fadeIn =
                new()
                {
                    To = 1d,
                    Duration = new Duration(TimeSpan.FromMilliseconds(HoverBarFadeInMsVE)),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.HoldEnd
                };

            expandedContent.BeginAnimation(OpacityProperty, fadeIn);
        }
        else
        {
            DoubleAnimation fadeOut =
                new()
                {
                    To = 0d,
                    Duration = new Duration(TimeSpan.FromMilliseconds(HoverBarFadeOutMsVE)),
                    FillBehavior = FillBehavior.HoldEnd
                };

            expandedContent.BeginAnimation(OpacityProperty, fadeOut);

            heightAnimation.Completed += (_, _) =>
            {
                int latestEpoch = isTopBar ? _topAnimEpochVE : _bottomAnimEpochVE;
                bool currentlyExpanded = isTopBar ? _topExpandedVE : _bottomExpandedVE;

                if (latestEpoch == currentEpoch && !currentlyExpanded && !bar.IsMouseOver)
                {
                    expandedContent.Visibility = Visibility.Collapsed;
                    handlePill.Visibility = Visibility.Visible;
                }
            };
        }

        bar.BeginAnimation(HeightProperty, heightAnimation);
    }

    private void AudioMuteButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ToggleAudioMuteRequestedVE?.Invoke(this, EventArgs.Empty);
        HostVE.FocusInputVE();
    }

    private void CaptureButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CaptureRequestedVE?.Invoke(this, EventArgs.Empty);
        HostVE.FocusInputVE();
    }

    private void RecordButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ToggleRecordingRequestedVE?.Invoke(this, EventArgs.Empty);
        HostVE.FocusInputVE();
    }

    private void FullscreenButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ToggleFullscreenRequestedVE?.Invoke(this, EventArgs.Empty);
    }

    private void CloseButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseRequestedVE?.Invoke(this, EventArgs.Empty);
    }

    private void NavBackButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AndroidNavigationRequestedVE?.Invoke(this, AndroidKeycodeBackVE);
        HostVE.FocusInputVE();
    }

    private void NavHomeButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AndroidNavigationRequestedVE?.Invoke(this, AndroidKeycodeHomeVE);
        HostVE.FocusInputVE();
    }

    private void NavRecentsButtonVE_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        AndroidNavigationRequestedVE?.Invoke(this, AndroidKeycodeAppSwitchVE);
        HostVE.FocusInputVE();
    }

    // ============================================================
    // OWNER CLOSE
    // ============================================================

    public void CloseFromOwnerVE()
    {
        if (!IsVisible)
        {
            return;
        }

        _allowCloseVE =
            true;

        try
        {
            Close();
        }
        finally
        {
            _allowCloseVE =
                false;
        }
    }

    // ============================================================
    // PRESENTATION CONFIGURATION
    // ============================================================

    private void ConfigurePresentationVE()
    {
        if (_fullscreenVE)
        {
            ConfigureFullscreenVE();

            return;
        }

        ConfigureWindowedVE();
    }

    // ============================================================
    // FULLSCREEN
    // ============================================================

    private void ConfigureFullscreenVE()
    {
        WindowStyle =
            System.Windows.WindowStyle.None;

        ResizeMode =
            System.Windows.ResizeMode.NoResize;

        Topmost =
            false;

        _targetLeftVE =
            _monitorVE.Left;

        _targetTopVE =
            _monitorVE.Top;

        _targetWidthVE =
            Math.Max(
                1,
                _monitorVE.Width);

        _targetHeightVE =
            Math.Max(
                1,
                _monitorVE.Height);
    }

    // ============================================================
    // WINDOWED
    // ============================================================

    private void ConfigureWindowedVE()
    {
        WindowStyle =
            System.Windows.WindowStyle.SingleBorderWindow;

        ResizeMode =
            System.Windows.ResizeMode.CanResize;

        MinWidth =
            480;

        MinHeight =
            320;

        int width =
            (int)Math.Round(
                _monitorVE.Width * 0.78,
                MidpointRounding.AwayFromZero);

        int height =
            (int)Math.Round(
                _monitorVE.Height * 0.78,
                MidpointRounding.AwayFromZero);

        int minimumWidth =
            Math.Min(
                480,
                _monitorVE.Width);

        int maximumWidth =
            Math.Max(
                480,
                _monitorVE.Width);

        int minimumHeight =
            Math.Min(
                320,
                _monitorVE.Height);

        int maximumHeight =
            Math.Max(
                320,
                _monitorVE.Height);

        width =
            Math.Clamp(
                width,
                minimumWidth,
                maximumWidth);

        height =
            Math.Clamp(
                height,
                minimumHeight,
                maximumHeight);

        _targetWidthVE =
            width;

        _targetHeightVE =
            height;

        _targetLeftVE =
            _monitorVE.Left +
            Math.Max(
                0,
                (_monitorVE.Width - width) / 2);

        _targetTopVE =
            _monitorVE.Top +
            Math.Max(
                0,
                (_monitorVE.Height - height) / 2);
    }

    // ============================================================
    // SOURCE INITIALIZED
    // ============================================================

    private void WindowRendererVE_SourceInitialized(
        object? sender,
        EventArgs e)
    {
        ApplyBoundsVE();
    }

    // ============================================================
    // LOADED
    // ============================================================

    private void WindowRendererVE_Loaded(
        object sender,
        System.Windows.RoutedEventArgs e)
    {
        ApplyBoundsVE();

        if (_maximizedVE)
            WindowState = System.Windows.WindowState.Maximized;

        Activate();

        HostVE.FocusInputVE();
    }

    // ============================================================
    // APPLY BOUNDS
    // ============================================================

    private void ApplyBoundsVE()
    {
        System.Windows.Interop.WindowInteropHelper helper =
            new(
                this);

        IntPtr handle =
            helper.Handle;

        if (handle == IntPtr.Zero)
        {
            return;
        }

        uint flags =
            SwpNoZOrderVE |
            SwpNoActivateVE |
            SwpFrameChangedVE |
            SwpShowWindowVE |
            SwpNoOwnerZOrderVE;

        bool success =
            SetWindowPos(
                handle,
                IntPtr.Zero,
                _targetLeftVE,
                _targetTopVE,
                _targetWidthVE,
                _targetHeightVE,
                flags);

        if (success)
        {
            return;
        }

        int error =
            Marshal.GetLastWin32Error();

        throw new Win32Exception(
            error,
            "No se pudo posicionar la ventana VisionEngine.");
    }

    // ============================================================
    // HOST KEYBOARD
    // ============================================================

    private void HostVE_KeyDownVE(
        object? sender,
        Forms.KeyEventArgs e)
    {
        if (
            e.KeyCode !=
            Forms.Keys.Escape)
        {
            return;
        }

        e.Handled =
            true;

        e.SuppressKeyPress =
            true;

        if (_fullscreenVE)
        {
            ExitFullscreenRequestedVE?.Invoke(
                this,
                EventArgs.Empty);
            return;
        }

        CloseRequestedVE?.Invoke(
            this,
            EventArgs.Empty);
    }

    // ============================================================
    // WPF KEYBOARD
    // ============================================================

    private void WindowRendererVE_PreviewKeyDown(
        object sender,
        System.Windows.Input.KeyEventArgs e)
    {
        if (
            e.Key !=
            System.Windows.Input.Key.Escape)
        {
            return;
        }

        e.Handled =
            true;

        if (_fullscreenVE)
        {
            ExitFullscreenRequestedVE?.Invoke(
                this,
                EventArgs.Empty);
            return;
        }

        CloseRequestedVE?.Invoke(
            this,
            EventArgs.Empty);
    }

    // ============================================================
    // DRAG & DROP BRIDGE
    // ============================================================

    private void HostVE_FilesDroppedVE(
        object? sender,
        VEExchangeFilesDroppedEventArgs e)
    {
        /*
         * VERendererWindow sólo propaga el evento.
         *
         * Aquí NO:
         *
         * - hacemos adb push
         * - consultamos serial
         * - consultamos NLServiceDeviceIdentity
         * - iniciamos polling
         *
         * NLUIWindowMain.VisionEngineVE recibe el evento
         * y usa el serial almacenado de la sesión.
         */
        FilesDroppedVE?.Invoke(
            this,
            e);
    }

    private void HostVE_DragEnteredVE(
        object? sender,
        EventArgs e)
    {
        DragEnteredVE?.Invoke(
            this,
            EventArgs.Empty);
    }

    private void HostVE_DragEndedVE(
        object? sender,
        EventArgs e)
    {
        DragEndedVE?.Invoke(
            this,
            EventArgs.Empty);
    }

    // ============================================================
    // CLOSING
    // ============================================================

    private void WindowRendererVE_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (_allowCloseVE)
        {
            return;
        }

        e.Cancel =
            true;

        CloseRequestedVE?.Invoke(
            this,
            EventArgs.Empty);
    }

    // ============================================================
    // CLOSED
    // ============================================================

    protected override void OnClosed(
        EventArgs e)
    {
        // ========================================================
        // HOVER BARS
        // ========================================================

        _topCollapseTimerVE.Stop();
        _bottomCollapseTimerVE.Stop();

        _topCollapseTimerVE.Tick -= TopCollapseTimerVE_Tick;
        _bottomCollapseTimerVE.Tick -= BottomCollapseTimerVE_Tick;

        _topBarVE.MouseEnter -= TopBarVE_MouseEnter;
        _topBarVE.MouseLeave -= TopBarVE_MouseLeave;
        _bottomBarVE.MouseEnter -= BottomBarVE_MouseEnter;
        _bottomBarVE.MouseLeave -= BottomBarVE_MouseLeave;

        _audioMuteButtonVE.Click -= AudioMuteButtonVE_Click;
        _captureButtonVE.Click -= CaptureButtonVE_Click;
        _recordButtonVE.Click -= RecordButtonVE_Click;
        _fullscreenButtonVE.Click -= FullscreenButtonVE_Click;
        _closeButtonVE.Click -= CloseButtonVE_Click;

        _navBackButtonVE.Click -= NavBackButtonVE_Click;
        _navHomeButtonVE.Click -= NavHomeButtonVE_Click;
        _navRecentsButtonVE.Click -= NavRecentsButtonVE_Click;

        // ========================================================
        // INPUT
        // ========================================================

        HostVE.KeyDownVE -=
            HostVE_KeyDownVE;

        // ========================================================
        // DRAG & DROP
        // ========================================================

        HostVE.FilesDroppedVE -=
            HostVE_FilesDroppedVE;

        HostVE.DragEnteredVE -=
            HostVE_DragEnteredVE;

        HostVE.DragEndedVE -=
            HostVE_DragEndedVE;

        // ========================================================
        // WINDOW
        // ========================================================

        PreviewKeyDown -=
            WindowRendererVE_PreviewKeyDown;

        Closing -=
            WindowRendererVE_Closing;

        SourceInitialized -=
            WindowRendererVE_SourceInitialized;

        Loaded -=
            WindowRendererVE_Loaded;

        base.OnClosed(
            e);
    }
}
