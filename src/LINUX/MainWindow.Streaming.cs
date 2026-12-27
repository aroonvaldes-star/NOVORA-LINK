using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using NOVORA.Linux.Streaming;
using NOVORA.Linux.VisionEngine;
using NOVORA.Streaming;
using AvaloniaControl = Avalonia.Controls.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private readonly NLStreamingService _streaming = new();
    private readonly NLStreamSettingsStore _streamSettingsStore =
        new(Path.Combine(PlatformRuntime.GetConfigDirectory(), "streaming.json"));
    private readonly Button _streamSaveConfigButton = new() { Content = "Guardar ajustes" };
    private readonly ComboBox _streamModeSelector = new();
    private readonly ComboBox _streamVideoSourceType = new();
    private readonly ComboBox _streamVideoSourceDevice = new();
    private readonly Button _streamRefreshSourcesButton = new() { Content = "↻ Detectar" };
    private readonly Button _streamSelectPreviewButton = new() { Content = "Elegir pantalla / Vista previa" };
    private readonly Button _streamStopPreviewButton = new() { Content = "■ Detener", IsVisible = false };
    private readonly Grid _streamPreviewActionRow = new() { ColumnDefinitions = new ColumnDefinitions("*,8,Auto"), IsVisible = false };
    private readonly Grid _streamVideoSourceDeviceRow = new() { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
    private readonly StackPanel _streamVideoSourceInputPanel = new() { Spacing = 6 };
    private readonly TextBlock _streamVideoSourceInputLabel = Caption("Dirección o dispositivo");
    private readonly TextBox _streamVideoSourceInput = StreamField("", "");
    private readonly TextBlock _streamVideoSourceHint = Caption("Elige qué quieres mostrar al transmitir o grabar.");
    private readonly CheckBox _streamDualScreenEnabled = new() { Content = "Activar doble pantalla (2 fuentes o 2 monitores)", Foreground = Brush("TextBrush") };
    private readonly StackPanel _streamDualScreenPanel = new() { Spacing = 8, IsVisible = false };
    private readonly ComboBox _streamDualLayoutSelector = new();
    private readonly ComboBox _streamDualPipSizeSelector = new();
    private readonly Button _streamDualSwapButton = new() { Content = "⇄ Intercambiar 1 ↔ 2" };
    private readonly Grid _streamDualOptionsRow = new() { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
    private readonly ComboBox _streamSecondarySourceType = new();
    private readonly ComboBox _streamSecondarySourceDevice = new();
    private readonly Button _streamRefreshSecondaryButton = new() { Content = "↻ Detectar" };
    private readonly Grid _streamSecondaryDeviceRow = new() { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
    private readonly Button _streamSelectSecondaryPreviewButton = new() { Content = "Elegir 2.ª pantalla / Vista previa" };
    private readonly Button _streamStopSecondaryPreviewButton = new() { Content = "■ Detener", IsVisible = false };
    private readonly Grid _streamSecondaryPreviewActionRow = new() { ColumnDefinitions = new ColumnDefinitions("*,8,Auto"), IsVisible = false };
    private readonly TextBlock _streamDualScreenHint = Caption("Combina 2 monitores físicos o pantalla + cámara/teléfono en un solo video.");
    private readonly LinuxStreamDualCompositor _dualCompositor = new();
    private readonly Dictionary<NLStreamVideoSource, string> _lastSecondaryInputs = new();
    private readonly Dictionary<NLStreamVideoSource, string> _lastSecondaryLabels = new();
    private NLStreamVideoSource _currentSecondarySourceKind = NLStreamVideoSource.Desktop;
    private volatile bool _activeDualScreenEnabled;
    private volatile int _activeSecondarySourceKindInt = (int)NLStreamVideoSource.Desktop;
    private volatile string _activeDualLayout = "side-by-side";
    private volatile int _activeDualPipScale = 28;
    private LinuxStreamCaptureProvider? _secondaryStreamCapture;
    private CancellationTokenSource? _secondaryPortalStartCts;
    private bool _secondaryCaptureStarting;
    private string? _secondaryCaptureLastError;
    private bool _syncingSecondarySourceUi;
    private readonly ComboBox _streamAudioOutputSelector = new();
    private readonly ComboBox _streamAudioInputSelector = new();
    private readonly Button _streamRefreshAudioButton = new() { Content = "↻ Detectar audio" };
    private readonly TextBlock _streamAudioSourceHint = Caption("Puedes activar el sonido del PC, el micrófono o ambos.");
    private IReadOnlyList<NLStreamAudioSourceOption> _discoveredAudioSources = Array.Empty<NLStreamAudioSourceOption>();
    private bool _syncingAudioSourceUi;
    private IReadOnlyList<NLStreamVideoSourceOption> _discoveredVideoSources = Array.Empty<NLStreamVideoSourceOption>();
    private readonly Dictionary<NLStreamVideoSource, string> _lastSourceInputs = new();
    private readonly Dictionary<NLStreamVideoSource, string> _lastSourceLabels = new();
    private NLStreamVideoSource _currentVideoSourceKind = NLStreamVideoSource.VisionEngine;
    private volatile int _activeStreamSourceKindInt = (int)NLStreamVideoSource.VisionEngine;
    private LinuxStreamCaptureProvider? _externalStreamCapture;
    private CancellationTokenSource? _portalStartCts;
    private bool _isStreamingPageVisible;
    private bool _externalCaptureStarting;
    private string? _externalCaptureLastError;
    private object? _lastPreviewFrameSource;
    private const string SavedSourceFallbackTag = " (guardado)";
    private bool _syncingVideoSourceUi;
    private readonly StackPanel _streamRtmpPanel = new() { Spacing = 8 };
    private readonly StackPanel _streamObsPanel = new() { Spacing = 8 };
    private readonly TextBox _streamRtmpUrl = StreamField("rtmp://servidor/live", "");
    private readonly TextBox _streamRtmpKey = StreamField("Pega tu clave de transmisión", "", password: true);
    private readonly TextBox _streamBitrate = StreamField("4500", "4500");
    private readonly TextBox _streamFps = StreamField("30", "30");
    private readonly TextBox _streamObsHost = StreamField("127.0.0.1", "127.0.0.1");
    private readonly TextBox _streamObsPort = StreamField("4455", "4455");
    private readonly TextBox _streamObsPassword = StreamField("Contraseña de OBS", "", password: true);
    private readonly TextBox _streamObsScene = StreamField("Nombre de la escena (opcional)", "");
    private readonly ComboBox _streamProfileSelector = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _streamProfileName = StreamField("Nombre del perfil (ej. Twitch 1080p)", "");
    private readonly Button _streamSaveProfileButton = new() { Content = "Guardar perfil" };
    private readonly Button _streamDeleteProfileButton = new() { Content = "Eliminar perfil" };
    private IReadOnlyList<NLStreamProfile> _streamProfiles = Array.Empty<NLStreamProfile>();
    private bool _syncingStreamProfileUi;
    private readonly TextBlock _streamState = new() { Text = "Detenido", FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brush("MutedBrush") };
    private readonly Button _streamStartButton = new() { Content = "▶ Iniciar en vivo" };
    private readonly Button _streamStopButton = new() { Content = "■ Detener vivo" };
    private readonly Button _streamControlRecButton = new() { Content = "● Grabar video" };

    private readonly ComboBox _streamEncoder = new()
    {
        ItemsSource = new[]
        {
            "Automático (recomendado)", "Procesador (CPU)", "NVIDIA (NVENC)", "Intel (QSV)", "AMD (AMF)"
        },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamPreset = new()
    {
        ItemsSource = new[]
        {
            "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"
        },
        SelectedIndex = 2,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamTune = new()
    {
        ItemsSource = new[]
        {
            "zerolatency", "film", "animation", "grain", "stillimage", "fastdecode", "none"
        },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamPixelFormat = new()
    {
        ItemsSource = new[] { "yuv420p", "nv12", "yuv422p" },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly TextBox _streamKeyframe = StreamField("2", "2");
    private readonly TextBox _streamAudioDevice = StreamField("Automático", "");
    private readonly TextBox _streamMicDevice = StreamField("Automático", "");
    private readonly TextBox _streamAudioBitrate = StreamField("160", "160");
    private readonly TextBox _streamVideoFilter = StreamField("Ej. scale=1280:720", "");
    private readonly CheckBox _streamAudioEnabled = new() { Content = "Audio del PC (salida)", Foreground = Brush("TextBrush") };
    private readonly CheckBox _streamMicEnabled = new() { Content = "Micrófono (entrada)", Foreground = Brush("TextBrush") };
    private readonly CheckBox _streamLowLatency = new() { Content = "Priorizar baja latencia", IsChecked = true, Foreground = Brush("TextBrush") };
    private readonly TextBox _streamRecordingDirectory = StreamField("Carpeta predeterminada (Vídeos/NOVORA)", "");
    private readonly Expander _streamAdvanced = new() { Header = "Ajustes avanzados", IsExpanded = false, Foreground = Brush("TextBrush") };

    private readonly TextBlock _streamMonitorState = new()
    {
        Text = "Sin emisión activa",
        FontSize = 15,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush("MutedBrush")
    };
    private readonly TextBlock _streamMonitorFps = MonitorValue("—");
    private readonly TextBlock _streamMonitorBitrate = MonitorValue("—");
    private readonly TextBlock _streamMonitorDuration = MonitorValue("—");
    private readonly TextBlock _streamMonitorHealth = MonitorValue("—");
    private readonly TextBlock _streamMonitorHealthLabel = Caption("RENDIMIENTO");
    private readonly TextBlock _streamMonitorDetail = new()
    {
        Text = "Inicia un en vivo o grabación para ver el estado en tiempo real.",
        Foreground = Brush("MutedBrush"),
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _streamPreviewBadge = new()
    {
        Text = "LISTO · SIN SEÑAL",
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        Foreground = Brush("TextBrush")
    };
    private readonly TextBlock _streamPreviewTitle = new()
    {
        Text = "Sin señal de video",
        FontSize = 14,
        FontWeight = FontWeight.Bold,
        Foreground = Brushes.White,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _streamPreviewSub = new()
    {
        Text = "Elige una pantalla, cámara o tu teléfono para ver la vista previa aquí.",
        FontSize = 12,
        Foreground = new SolidColorBrush(Color.Parse("#D6E2F5")),
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _streamPreviewMeta = new()
    {
        Text = "Listo para transmitir o grabar",
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush("TextBrush"),
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Image _streamPreviewImage = new()
    {
        Stretch = Stretch.Uniform,
        IsVisible = false,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch
    };
    private readonly Border _streamPreviewFrameHost = new()
    {
        CornerRadius = new CornerRadius(8),
        Background = new SolidColorBrush(Color.Parse("#070C16")),
        BorderBrush = Brush("BorderBrush"),
        BorderThickness = new Thickness(1),
        ClipToBounds = true,
        MinHeight = 156,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Border _streamPreviewViewport = new()
    {
        CornerRadius = new CornerRadius(10),
        Background = Brush("PanelBrush2"),
        BorderBrush = Brush("BorderBrush"),
        BorderThickness = new Thickness(1),
        MinHeight = 250,
        Padding = new Thickness(12)
    };
    private readonly Button _streamPreviewRecButton = new() { Content = "● Grabar" };
    private readonly Button _streamPreviewMuteButton = new() { Content = "🔊 Audio" };
    private readonly Button _streamPreviewAspectButton = new() { Content = "AUTO" };
    private readonly List<Button> _streamModeButtons = new();
    private readonly List<Button> _streamChatFilterButtons = new();
    private readonly DispatcherTimer _streamPreviewTimer = new() { Interval = TimeSpan.FromMilliseconds(66) };
    private StackPanel _streamPreviewCenterInfo = null!;
    private bool _streamPreviewTimerHooked;
    private WriteableBitmap? _streamPreviewBitmap;
    private int _streamPreviewBitmapWidth;
    private int _streamPreviewBitmapHeight;
    private byte[]? _streamPreviewRgba;
    private long _streamPreviewFrameSequence;
    private int _streamPreviewVideoWidth;
    private int _streamPreviewVideoHeight;
    private DateTime _streamFpsWindowStartUtc = DateTime.UtcNow;
    private long _streamFpsWindowFrames;
    private double _streamMeasuredVeFps;
    private bool _streamMonitorShowingVe;
    private readonly StackPanel _streamChatList = new() { Spacing = 6 };
    private readonly ScrollViewer _streamChatScroll = new() { MaxHeight = 104 };
    private readonly TextBox _streamChatInput = StreamField("Escribe un mensaje en el chat...", "");
    private readonly TextBlock _streamChatCount = new() { Text = "0 msgs", FontSize = 11, Foreground = Brush("MutedBrush"), VerticalAlignment = VerticalAlignment.Center };
    private string _streamViewMode = "AUTO";
    private string _streamAspectMode = "AUTO";
    private bool _streamPreviewMuted;
    private bool _lastAppliedPreviewMuted;
    private bool _streamPreviewMuteDirty;
    private LinuxVisionRuntime? _lastMuteSyncedRuntime;
    private bool _streamTransitionBusy;
    private bool _streamRecBusy;
    private bool _streamMonitorRefreshBusy;
    private string _streamChatFilter = "Todos";
    private readonly List<(string Plat, string Color, string User, string Time, string Text)> _streamChatItems = new();

    private AvaloniaControl BuildStreamingPage()
    {
        var content = PageContent();

        _streamModeSelector.ItemsSource = new[] { "Directo (YouTube, Twitch, Restream...)", "OBS Studio" };
        _streamModeSelector.SelectedIndex = 0;
        _streamModeSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamModeSelector);
        _streamModeSelector.SelectionChanged += (_, _) => UpdateStreamingPanels();

        _streamVideoSourceType.ItemsSource = new[]
        {
            "Teléfono (VisionEngine)",
            "Pantalla / Monitor",
            "Ventana de aplicación",
            "Cámara / Capturadora",
            "Enlace o archivo de video"
        };
        _streamVideoSourceType.SelectedIndex = 0;
        _streamVideoSourceType.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamVideoSourceType);
        _streamVideoSourceType.SelectionChanged += (_, _) => OnVideoSourceTypeChanged();

        _streamVideoSourceDevice.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamVideoSourceDevice);
        _streamVideoSourceDevice.SelectionChanged += (_, _) => OnVideoSourceDeviceChanged();
        StyleFlatButton(_streamRefreshSourcesButton);
        _streamRefreshSourcesButton.Height = 38;
        _streamRefreshSourcesButton.Click += (_, _) =>
        {
            RefreshDiscoveredVideoSources(announce: true);
            if (IsWaylandPortalSelected())
                _ = TriggerExternalCapturePreviewAsync();
        };
        StylePrimaryButton(_streamSelectPreviewButton);
        _streamSelectPreviewButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamSelectPreviewButton.Height = 36;
        _streamSelectPreviewButton.Click += (_, _) => _ = TriggerExternalCapturePreviewAsync();
        StyleFlatButton(_streamStopPreviewButton);
        _streamStopPreviewButton.Height = 36;
        _streamStopPreviewButton.Click += (_, _) => StopExternalPreviewByUser();
        _streamPreviewActionRow.Children.Add(_streamSelectPreviewButton);
        Grid.SetColumn(_streamStopPreviewButton, 2);
        _streamPreviewActionRow.Children.Add(_streamStopPreviewButton);
        _streamVideoSourceDeviceRow.Children.Add(_streamVideoSourceDevice);
        Grid.SetColumn(_streamRefreshSourcesButton, 2);
        _streamVideoSourceDeviceRow.Children.Add(_streamRefreshSourcesButton);

        _streamVideoSourceInput.TextChanged += (_, _) =>
        {
            if (!_syncingVideoSourceUi)
            {
                NLStreamVideoSource kind = SelectedVideoSource();
                if (kind != NLStreamVideoSource.VisionEngine)
                    _lastSourceInputs[kind] = _streamVideoSourceInput.Text?.Trim() ?? "";
                UpdateStreamingPreview();
            }
        };
        _streamVideoSourceInputPanel.Children.Add(_streamVideoSourceInputLabel);
        _streamVideoSourceInputPanel.Children.Add(_streamVideoSourceInput);
        _streamVideoSourceHint.TextWrapping = TextWrapping.Wrap;

        _streamDualLayoutSelector.ItemsSource = new[]
        {
            "Lado a lado (2 monitores / 2 fuentes)",
            "Recuadro abajo derecha (PiP)",
            "Recuadro abajo izquierda (PiP)",
            "Arriba y abajo"
        };
        _streamDualLayoutSelector.SelectedIndex = 0;
        _streamDualLayoutSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamDualLayoutSelector);
        _streamDualLayoutSelector.SelectionChanged += (_, _) => OnDualScreenLayoutChanged();

        _streamDualPipSizeSelector.ItemsSource = new[]
        {
            "Recuadro pequeño",
            "Recuadro mediano",
            "Recuadro grande"
        };
        _streamDualPipSizeSelector.SelectedIndex = 1;
        _streamDualPipSizeSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamDualPipSizeSelector);
        _streamDualPipSizeSelector.SelectionChanged += (_, _) => OnDualScreenLayoutChanged();

        StyleFlatButton(_streamDualSwapButton);
        _streamDualSwapButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamDualSwapButton.Height = 38;
        _streamDualSwapButton.Click += (_, _) => SwapDualScreenSources();

        _streamDualOptionsRow.Children.Add(_streamDualPipSizeSelector);
        Grid.SetColumn(_streamDualSwapButton, 2);
        _streamDualOptionsRow.Children.Add(_streamDualSwapButton);

        _streamSecondarySourceType.ItemsSource = new[]
        {
            "Pantalla / 2.º Monitor",
            "Ventana de aplicación",
            "Cámara / Capturadora",
            "Teléfono (VisionEngine)"
        };
        _streamSecondarySourceType.SelectedIndex = 0;
        _streamSecondarySourceType.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamSecondarySourceType);
        _streamSecondarySourceType.SelectionChanged += (_, _) => OnSecondarySourceTypeChanged();

        _streamSecondarySourceDevice.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamSecondarySourceDevice);
        _streamSecondarySourceDevice.SelectionChanged += (_, _) => OnSecondarySourceDeviceChanged();

        StyleFlatButton(_streamRefreshSecondaryButton);
        _streamRefreshSecondaryButton.Height = 38;
        _streamRefreshSecondaryButton.Click += (_, _) =>
        {
            RefreshDiscoveredVideoSources(announce: true);
            if (IsSecondaryWaylandPortalSelected())
                _ = TriggerSecondaryCapturePreviewAsync();
        };
        _streamSecondaryDeviceRow.Children.Add(_streamSecondarySourceDevice);
        Grid.SetColumn(_streamRefreshSecondaryButton, 2);
        _streamSecondaryDeviceRow.Children.Add(_streamRefreshSecondaryButton);

        StylePrimaryButton(_streamSelectSecondaryPreviewButton);
        _streamSelectSecondaryPreviewButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamSelectSecondaryPreviewButton.Height = 36;
        _streamSelectSecondaryPreviewButton.Click += (_, _) => _ = TriggerSecondaryCapturePreviewAsync();

        StyleFlatButton(_streamStopSecondaryPreviewButton);
        _streamStopSecondaryPreviewButton.Height = 36;
        _streamStopSecondaryPreviewButton.Click += (_, _) => StopSecondaryPreviewByUser();

        _streamSecondaryPreviewActionRow.Children.Add(_streamSelectSecondaryPreviewButton);
        Grid.SetColumn(_streamStopSecondaryPreviewButton, 2);
        _streamSecondaryPreviewActionRow.Children.Add(_streamStopSecondaryPreviewButton);
        _streamDualScreenHint.TextWrapping = TextWrapping.Wrap;

        _streamDualScreenPanel.Children.Add(Caption("Diseño de doble pantalla"));
        _streamDualScreenPanel.Children.Add(_streamDualLayoutSelector);
        _streamDualScreenPanel.Children.Add(_streamDualOptionsRow);
        _streamDualScreenPanel.Children.Add(Caption("Segunda pantalla o fuente"));
        _streamDualScreenPanel.Children.Add(_streamSecondarySourceType);
        _streamDualScreenPanel.Children.Add(_streamSecondaryDeviceRow);
        _streamDualScreenPanel.Children.Add(_streamSecondaryPreviewActionRow);
        _streamDualScreenPanel.Children.Add(_streamDualScreenHint);

        _streamDualScreenEnabled.IsCheckedChanged += (_, _) => OnDualScreenToggled();

        var dualDivider = new Border
        {
            Height = 1,
            Background = Brush("BorderBrush"),
            Margin = new Thickness(0, 4, 0, 2)
        };

        _streamAudioOutputSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamAudioOutputSelector);
        _streamAudioOutputSelector.SelectionChanged += (_, _) => OnAudioOutputChanged();

        _streamAudioInputSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamAudioInputSelector);
        _streamAudioInputSelector.SelectionChanged += (_, _) => OnAudioInputChanged();

        StyleFlatButton(_streamRefreshAudioButton);
        _streamRefreshAudioButton.Padding = new Thickness(10, 4);
        _streamRefreshAudioButton.FontSize = 12;
        _streamRefreshAudioButton.Click += (_, _) => RefreshDiscoveredAudioSources(announce: true);

        _streamAudioEnabled.IsCheckedChanged += (_, _) => UpdateAudioSelectorEnabledState();
        _streamMicEnabled.IsCheckedChanged += (_, _) => UpdateAudioSelectorEnabledState();
        _streamAudioDevice.TextChanged += (_, _) =>
        {
            if (!_syncingAudioSourceUi)
                SyncAudioOutputSelectorFromText(_streamAudioDevice.Text?.Trim() ?? "");
        };
        _streamMicDevice.TextChanged += (_, _) =>
        {
            if (!_syncingAudioSourceUi)
                SyncAudioInputSelectorFromText(_streamMicDevice.Text?.Trim() ?? "");
        };
        _streamAudioSourceHint.TextWrapping = TextWrapping.Wrap;

        var audioHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 6, 0, 0) };
        audioHeader.Children.Add(Label("AUDIO (SALIDA Y ENTRADA)", "AccentTextBrush", 11, true));
        Grid.SetColumn(_streamRefreshAudioButton, 1);
        audioHeader.Children.Add(_streamRefreshAudioButton);

        var sourceDivider = new Border
        {
            Height = 1,
            Background = Brush("BorderBrush"),
            Margin = new Thickness(0, 4, 0, 2)
        };

        var sourceCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("VIDEO Y AUDIO", "AccentTextBrush", 11, true),
                SectionTitle("Qué capturar"),
                Caption("Fuente de video"),
                _streamVideoSourceType,
                _streamVideoSourceDeviceRow,
                _streamVideoSourceInputPanel,
                _streamPreviewActionRow,
                _streamVideoSourceHint,
                dualDivider,
                _streamDualScreenEnabled,
                _streamDualScreenPanel,
                sourceDivider,
                audioHeader,
                _streamAudioEnabled,
                _streamAudioOutputSelector,
                _streamMicEnabled,
                _streamAudioInputSelector,
                _streamAudioSourceHint
            }
        });

        _streamRtmpPanel.Children.Add(Caption("Servidor de transmisión (RTMP)"));
        _streamRtmpPanel.Children.Add(_streamRtmpUrl);
        _streamRtmpPanel.Children.Add(Caption("Clave de transmisión"));
        _streamRtmpPanel.Children.Add(_streamRtmpKey);
        var qualityLabels = TwoColumns(Caption("Calidad (kbps)"), Caption("Fluidez (FPS)"));
        _streamRtmpPanel.Children.Add(qualityLabels);
        _streamRtmpPanel.Children.Add(TwoColumns(_streamBitrate, _streamFps));
        _streamRtmpPanel.Children.Add(Caption("Carpeta donde guardar grabaciones"));
        _streamRtmpPanel.Children.Add(_streamRecordingDirectory);

        _streamObsPanel.Children.Add(TwoColumns(Caption("Dirección de OBS"), Caption("Puerto")));
        _streamObsPanel.Children.Add(TwoColumns(_streamObsHost, _streamObsPort));
        _streamObsPanel.Children.Add(Caption("Contraseña de OBS"));
        _streamObsPanel.Children.Add(_streamObsPassword);
        _streamObsPanel.Children.Add(Caption("Escena de OBS (opcional)"));
        _streamObsPanel.Children.Add(_streamObsScene);

        var advanced = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        advanced.Children.Add(Caption("Codificador de video"));
        StyleSelector(_streamEncoder);
        StyleSelector(_streamPreset);
        StyleSelector(_streamTune);
        StyleSelector(_streamPixelFormat);
        advanced.Children.Add(_streamEncoder);
        advanced.Children.Add(TwoColumns(Caption("Velocidad de compresión"), Caption("Optimización")));
        advanced.Children.Add(TwoColumns(_streamPreset, _streamTune));
        advanced.Children.Add(Caption("Segundos entre fotogramas clave"));
        advanced.Children.Add(_streamKeyframe);
        advanced.Children.Add(_streamLowLatency);
        advanced.Children.Add(TwoColumns(Caption("Calidad de audio (kbps)"), Caption("Formato de color")));
        advanced.Children.Add(TwoColumns(_streamAudioBitrate, _streamPixelFormat));
        advanced.Children.Add(Caption("Salida de audio manual (opcional)"));
        advanced.Children.Add(_streamAudioDevice);
        advanced.Children.Add(Caption("Micrófono manual (opcional)"));
        advanced.Children.Add(_streamMicDevice);
        advanced.Children.Add(Caption("Filtro de video personalizado (opcional)"));
        advanced.Children.Add(_streamVideoFilter);
        _streamAdvanced.Content = advanced;

        StylePrimaryButton(_streamStartButton);
        _streamStartButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamStartButton.Height = 38;
        _streamStartButton.Click += (_, _) => _ = StartStreamingAsync();

        StyleFlatButton(_streamStopButton);
        _streamStopButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamStopButton.Height = 38;
        _streamStopButton.Click += (_, _) => _ = StopStreamingAsync();

        StyleFlatButton(_streamControlRecButton);
        _streamControlRecButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamControlRecButton.Height = 38;
        _streamControlRecButton.Click += (_, _) => _ = ToggleStreamingRecordingAsync();

        StyleFlatButton(_streamSaveConfigButton);
        _streamSaveConfigButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamSaveConfigButton.Height = 38;
        _streamSaveConfigButton.Click += (_, _) => SaveStreamingSettings();

        var controlRow1 = TwoColumns(_streamStartButton, _streamStopButton);
        var controlRow2 = TwoColumns(_streamControlRecButton, _streamSaveConfigButton);

        var ctrlCard = Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Label("CONTROL", "AccentTextBrush", 11, true),
                SectionTitle("Transmisión y grabación"),
                _streamState,
                controlRow1,
                controlRow2
            }
        });

        var refreshMonitor = new Button { Content = "↻ Actualizar", Padding = new Thickness(10, 4), FontSize = 12 };
        StyleFlatButton(refreshMonitor);
        refreshMonitor.Click += (_, _) => _ = RefreshStreamMonitorAsync();

        var monitorHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        monitorHeader.Children.Add(Label("ESTADO EN VIVO", "AccentTextBrush", 11, true));
        Grid.SetColumn(refreshMonitor, 1);
        monitorHeader.Children.Add(refreshMonitor);

        var metricsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), Margin = new Thickness(0, 4, 0, 2) };
        var metricControls = new[]
        {
            StreamMetric("FPS", _streamMonitorFps),
            StreamMetric("BITRATE", _streamMonitorBitrate),
            StreamMetric("TIEMPO", _streamMonitorDuration),
            StreamMetric(_streamMonitorHealthLabel, _streamMonitorHealth)
        };
        for (int i = 0; i < metricControls.Length; i++)
        {
            Grid.SetColumn(metricControls[i], i);
            metricsGrid.Children.Add(metricControls[i]);
        }

        var monitor = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                monitorHeader,
                SectionTitle("Estado de la señal"),
                _streamMonitorState,
                metricsGrid,
                _streamMonitorDetail
            }
        };
        var monitorCard = Card(monitor);

        StyleSelector(_streamProfileSelector);
        _streamProfileSelector.SelectionChanged += (_, _) => OnStreamProfileSelected();
        StyleFlatButton(_streamSaveProfileButton);
        _streamSaveProfileButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamSaveProfileButton.Height = 36;
        _streamSaveProfileButton.Click += (_, _) => SaveCurrentStreamProfile();
        StyleFlatButton(_streamDeleteProfileButton);
        _streamDeleteProfileButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _streamDeleteProfileButton.Height = 36;
        _streamDeleteProfileButton.Click += (_, _) => DeleteSelectedStreamProfile();

        var configCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("DESTINO Y PERFIL", "AccentTextBrush", 11, true),
                SectionTitle("Dónde transmitir y perfiles guardados"),
                Caption("Perfil de stream guardado"),
                _streamProfileSelector,
                _streamProfileName,
                TwoColumns(_streamSaveProfileButton, _streamDeleteProfileButton),
                Caption("Modo de envío"),
                _streamModeSelector,
                _streamRtmpPanel,
                _streamObsPanel,
                _streamAdvanced
            }
        });

        // Columna derecha: VISTA PREVIA + CHAT EN VIVO
        _streamModeButtons.Clear();
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (string m in new[] { "AUTO", "LIVE", "REC" })
        {
            var mb = new Button { Content = m, Tag = m, Padding = new Thickness(12, 5), Height = 32, FontSize = 11, FontWeight = FontWeight.Bold };
            StyleFlatButton(mb);
            string captured = m;
            mb.Click += (_, _) => { _streamViewMode = captured; UpdateStreamingPreview(); };
            _streamModeButtons.Add(mb);
            modeRow.Children.Add(mb);
        }

        _streamPreviewCenterInfo = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(16, 12),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _streamPreviewTitle, _streamPreviewSub }
        };
        var frameStage = new Grid();
        frameStage.Children.Add(_streamPreviewImage);
        frameStage.Children.Add(_streamPreviewCenterInfo);
        _streamPreviewFrameHost.Child = frameStage;

        _streamPreviewFrameHost.Margin = new Thickness(0, 8);
        var previewOverlay = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        previewOverlay.Children.Add(new Border
        {
            Background = Brush("InputBackgroundBrush"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _streamPreviewBadge
        });
        Grid.SetRow(_streamPreviewFrameHost, 1);
        previewOverlay.Children.Add(_streamPreviewFrameHost);
        var metaPill = new Border
        {
            Background = Brush("InputBackgroundBrush"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 5),
            Child = _streamPreviewMeta
        };
        Grid.SetRow(metaPill, 2);
        previewOverlay.Children.Add(metaPill);
        _streamPreviewViewport.Child = previewOverlay;

        StyleFlatButton(_streamPreviewRecButton);
        _streamPreviewRecButton.Height = 32;
        _streamPreviewRecButton.Padding = new Thickness(10, 4);
        _streamPreviewRecButton.FontSize = 12;
        _streamPreviewRecButton.Click += (_, _) => _ = ToggleStreamingRecordingAsync();

        StyleFlatButton(_streamPreviewMuteButton);
        _streamPreviewMuteButton.Height = 32;
        _streamPreviewMuteButton.Padding = new Thickness(10, 4);
        _streamPreviewMuteButton.FontSize = 12;
        _streamPreviewMuteButton.Click += (_, _) =>
        {
            _streamPreviewMuted = !_streamPreviewMuted;
            if (_host.VisionRuntime is { } runtime)
            {
                runtime.AudioMuted = _streamPreviewMuted;
                _lastMuteSyncedRuntime = runtime;
                _lastAppliedPreviewMuted = _streamPreviewMuted;
                _streamPreviewMuteDirty = false;
            }
            else
            {
                _streamPreviewMuteDirty = true;
            }
            _streamPreviewMuteButton.Content = _streamPreviewMuted ? "🔇 Silencio" : "🔊 Audio";
            UpdateStreamingPreview();
        };

        StyleFlatButton(_streamPreviewAspectButton);
        _streamPreviewAspectButton.Height = 32;
        _streamPreviewAspectButton.Padding = new Thickness(10, 4);
        _streamPreviewAspectButton.FontSize = 12;
        _streamPreviewAspectButton.Click += (_, _) =>
        {
            _streamAspectMode = _streamAspectMode switch
            {
                "AUTO" => "16:9",
                "16:9" => "9:16",
                _ => "AUTO"
            };
            UpdateStreamingPreview();
        };
        if (!_streamPreviewTimerHooked)
        {
            _streamPreviewTimerHooked = true;
            _streamPreviewTimer.Tick += (_, _) => UpdateStreamingPreview();
            Closed += (_, _) =>
            {
                DisposeExternalStreamCapture();
                DisposeSecondaryStreamCapture();
                DisposeStreamPreviewBitmap();
            };
        }

        var previewQuickControls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { _streamPreviewMuteButton, _streamPreviewAspectButton, _streamPreviewRecButton }
        };
        var previewTopBar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        previewTopBar.Children.Add(modeRow);
        Grid.SetColumn(previewQuickControls, 1);
        previewTopBar.Children.Add(previewQuickControls);

        var previewCard = Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Label("VISTA PREVIA", "AccentTextBrush", 11, true),
                previewTopBar,
                _streamPreviewViewport
            }
        });

        _streamChatFilterButtons.Clear();
        var chatHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (string p in new[] { "Todos", "TW", "YT", "KK" })
        {
            var fb = new Button { Content = p, Tag = p, Padding = new Thickness(10, 4), Height = 30, FontSize = 11, FontWeight = FontWeight.Bold };
            StyleFlatButton(fb);
            string captured = p;
            fb.Click += (_, _) => { _streamChatFilter = captured; UpdateChatFilterButtons(); RenderStreamChat(); };
            _streamChatFilterButtons.Add(fb);
            filterRow.Children.Add(fb);
        }
        UpdateChatFilterButtons();
        chatHeader.Children.Add(filterRow);
        var clearChat = new Button { Content = "Limpiar", Padding = new Thickness(10, 4), Height = 30, FontSize = 11 };
        StyleFlatButton(clearChat);
        clearChat.Click += (_, _) => { _streamChatItems.Clear(); RenderStreamChat(); };
        var chatRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _streamChatCount, clearChat } };
        Grid.SetColumn(chatRight, 1);
        chatHeader.Children.Add(chatRight);

        _streamChatScroll.Content = _streamChatList;
        var sendChat = new Button { Content = "Enviar", Padding = new Thickness(14, 6), Height = 38 };
        StylePrimaryButton(sendChat);
        sendChat.Click += (_, _) => SendStreamChatMessage();
        var chatInputRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        chatInputRow.Children.Add(_streamChatInput);
        Grid.SetColumn(sendChat, 2);
        chatInputRow.Children.Add(sendChat);

        var chatCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("CHAT EN VIVO", "AccentTextBrush", 11, true),
                chatHeader,
                _streamChatScroll,
                chatInputRow
            }
        });

        var leftCol = new StackPanel { Spacing = 0, Children = { ctrlCard, sourceCard, monitorCard, configCard } };
        var rightCol = new StackPanel { Spacing = 0, Children = { previewCard, chatCard } };
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        mainGrid.Children.Add(leftCol);
        Grid.SetColumn(rightCol, 2);
        mainGrid.Children.Add(rightCol);
        content.Children.Add(mainGrid);

        _streaming.SetVisionEngineFrameProvider(TryGetActiveStreamFrame);
        _streaming.StatusChanged += message => Dispatcher.UIThread.Post(() =>
        {
            SetMessage("Streaming: " + message);
            OnStreamingActivityChanged();
            UpdateStreamingState();
        });
        _streaming.MonitorChanged += sample => Dispatcher.UIThread.Post(() =>
            UpdateStreamingMonitor(sample));
        _streaming.RecordingChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            OnStreamingActivityChanged();
            UpdateStreamingPreview();
        });

        RefreshDiscoveredVideoSources(announce: false);
        RefreshDiscoveredAudioSources(announce: false);
        LoadStreamingSettings();
        PopulateAudioSourceControls();
        UpdateStreamingPanels();
        UpdateStreamingState();
        UpdateStreamingMonitor(_streaming.LastSample ?? IdleStreamSample(NLStreamMode.Rtmp));
        RenderStreamChat();
        return ScrollPage(content);
    }

    private void LoadStreamingSettings()
    {
        if (!_streamSettingsStore.Exists)
        {
            RefreshStreamProfilesUi(Array.Empty<NLStreamProfile>(), "");
            return;
        }
        try
        {
            NLStreamSettingsCatalog catalog = _streamSettingsStore.LoadCatalog();
            ApplyStreamingSettingsToUi(catalog.Active);
            RefreshStreamProfilesUi(catalog.Profiles, catalog.ActiveProfileName);
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: no se pudo cargar la configuración guardada: " + ex.Message, "#fbbf24");
        }
    }

    private void ApplyStreamingSettingsToUi(NLStreamSettings saved)
    {
        _lastSourceInputs[saved.VideoSource] = saved.VideoSourceInput;
        if (!string.IsNullOrWhiteSpace(saved.VideoSourceLabel))
            _lastSourceLabels[saved.VideoSource] = StripSavedSourceFallbackTag(saved.VideoSourceLabel);
        _currentVideoSourceKind = saved.VideoSource;
        _activeStreamSourceKindInt = (int)saved.VideoSource;
        _currentSecondarySourceKind = saved.SecondaryVideoSource == NLStreamVideoSource.Custom
            ? NLStreamVideoSource.Desktop
            : saved.SecondaryVideoSource;
        _lastSecondaryInputs[_currentSecondarySourceKind] = saved.SecondaryVideoSourceInput;
        if (!string.IsNullOrWhiteSpace(saved.SecondaryVideoSourceLabel))
            _lastSecondaryLabels[_currentSecondarySourceKind] = StripSavedSourceFallbackTag(saved.SecondaryVideoSourceLabel);

        _syncingVideoSourceUi = true;
        _syncingSecondarySourceUi = true;
        try
        {
            _streamModeSelector.SelectedIndex = saved.Mode == NLStreamMode.ObsWebSocket ? 1 : 0;
            _streamVideoSourceType.SelectedIndex = saved.VideoSource switch
            {
                NLStreamVideoSource.VisionEngine => 0,
                NLStreamVideoSource.Desktop => 1,
                NLStreamVideoSource.Window => 2,
                NLStreamVideoSource.Camera => 3,
                NLStreamVideoSource.Custom => 4,
                _ => 0
            };
            _streamDualScreenEnabled.IsChecked = saved.DualScreenEnabled;
            _streamDualLayoutSelector.SelectedIndex = saved.DualScreenLayout switch
            {
                "pip-br" => 1,
                "pip-bl" => 2,
                "top-bottom" => 3,
                _ => 0
            };
            _streamDualPipSizeSelector.SelectedIndex = saved.DualScreenPipScalePercent switch
            {
                <= 24 => 0,
                >= 33 => 2,
                _ => 1
            };
            _streamSecondarySourceType.SelectedIndex = _currentSecondarySourceKind switch
            {
                NLStreamVideoSource.Window => 1,
                NLStreamVideoSource.Camera => 2,
                NLStreamVideoSource.VisionEngine => 3,
                _ => 0
            };
            _streamRtmpUrl.Text = saved.RtmpUrl;
            _streamRtmpKey.Text = saved.RtmpKey;
            _streamBitrate.Text = saved.BitrateKbps.ToString(CultureInfo.InvariantCulture);
            _streamFps.Text = saved.Fps.ToString(CultureInfo.InvariantCulture);
            _streamObsHost.Text = saved.ObsHost;
            _streamObsPort.Text = saved.ObsPort.ToString(CultureInfo.InvariantCulture);
            _streamObsPassword.Text = saved.ObsPassword;
            _streamObsScene.Text = saved.ObsScene;
            _streamEncoder.SelectedIndex = saved.Encoder switch
            {
                "libx264" => 1,
                "h264_nvenc" => 2,
                "h264_qsv" => 3,
                "h264_amf" => 4,
                _ => 0
            };
            SelectComboString(_streamPreset, saved.Preset);
            SelectComboString(_streamTune, saved.Tune);
            SelectComboString(_streamPixelFormat, saved.PixelFormat);
            _streamKeyframe.Text = saved.KeyframeSeconds.ToString(CultureInfo.InvariantCulture);
            _streamAudioEnabled.IsChecked = saved.AudioEnabled;
            _streamMicEnabled.IsChecked = saved.MicrophoneEnabled;
            _streamLowLatency.IsChecked = saved.LowLatency;
            _streamAudioBitrate.Text = saved.AudioBitrateKbps.ToString(CultureInfo.InvariantCulture);
            _streamAudioDevice.Text = saved.AudioDevice;
            _streamMicDevice.Text = saved.MicrophoneDevice;
            _streamVideoFilter.Text = saved.VideoFilter;
            _streamRecordingDirectory.Text = saved.RecordingDirectory;
            _streamVideoSourceInput.Text = saved.VideoSourceInput;
        }
        finally
        {
            _syncingVideoSourceUi = false;
            _syncingSecondarySourceUi = false;
        }
        PopulateVideoSourceControls();
        PopulateSecondaryVideoSourceControls();
        SyncDualScreenStateFromUi();
        PopulateAudioSourceControls();
        UpdateStreamingPanels();
    }

    private void RefreshStreamProfilesUi(IReadOnlyList<NLStreamProfile> profiles, string activeProfileName)
    {
        _streamProfiles = profiles;
        _syncingStreamProfileUi = true;
        try
        {
            var labels = new List<string> { "Sin perfil seleccionado" };
            labels.AddRange(profiles.Select(p => p.Name));
            _streamProfileSelector.ItemsSource = labels;
            int selected = 0;
            if (!string.IsNullOrWhiteSpace(activeProfileName))
            {
                for (int i = 0; i < profiles.Count; i++)
                {
                    if (string.Equals(profiles[i].Name, activeProfileName, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = i + 1;
                        break;
                    }
                }
            }
            _streamProfileSelector.SelectedIndex = selected;
            _streamProfileName.Text = selected > 0 ? profiles[selected - 1].Name : "";
            _streamDeleteProfileButton.IsEnabled = selected > 0;
        }
        finally
        {
            _syncingStreamProfileUi = false;
        }
    }

    private void OnStreamProfileSelected()
    {
        if (_syncingStreamProfileUi) return;
        int idx = _streamProfileSelector.SelectedIndex - 1;
        _streamDeleteProfileButton.IsEnabled = idx >= 0 && idx < _streamProfiles.Count;
        if (idx < 0 || idx >= _streamProfiles.Count) return;

        NLStreamProfile profile = _streamProfiles[idx];
        _streamProfileName.Text = profile.Name;
        ApplyStreamingSettingsToUi(profile.Settings);
        TryAutoSaveStreamingSettings(profile.Settings);
        SetMessage($"Perfil de stream «{profile.Name}» cargado (incluye clave y ajustes).");
    }

    private void SaveCurrentStreamProfile()
    {
        string name = _streamProfileName.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name))
        {
            int idx = _streamProfileSelector.SelectedIndex - 1;
            if (idx >= 0 && idx < _streamProfiles.Count)
                name = _streamProfiles[idx].Name;
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            SetMessage("Escribe un nombre para guardar el perfil de stream.", "#fbbf24");
            return;
        }
        try
        {
            NLStreamSettingsCatalog updated = _streamSettingsStore.SaveProfile(name, ReadStreamingSettings());
            RefreshStreamProfilesUi(updated.Profiles, updated.ActiveProfileName);
            SetMessage($"Perfil de stream «{name}» y sus claves guardados correctamente.", "#4ade80");
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: no se pudo guardar el perfil: " + ex.Message, "#fbbf24");
        }
    }

    private void DeleteSelectedStreamProfile()
    {
        int idx = _streamProfileSelector.SelectedIndex - 1;
        string name = idx >= 0 && idx < _streamProfiles.Count
            ? _streamProfiles[idx].Name
            : (_streamProfileName.Text?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            NLStreamSettingsCatalog updated = _streamSettingsStore.DeleteProfile(name);
            RefreshStreamProfilesUi(updated.Profiles, updated.ActiveProfileName);
            SetMessage($"Perfil de stream «{name}» eliminado.");
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: no se pudo eliminar el perfil: " + ex.Message, "#fbbf24");
        }
    }

    private void SaveStreamingSettings()
    {
        try
        {
            _streamSettingsStore.Save(ReadStreamingSettings());
            SetMessage("Configuración y claves de LIVE / REC guardadas (cifradas localmente).", "#4ade80");
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: no se pudo guardar la configuración: " + ex.Message, "#fbbf24");
        }
    }

    private void TryAutoSaveStreamingSettings(NLStreamSettings settings)
    {
        try
        {
            _streamSettingsStore.Save(settings);
        }
        catch
        {
            // El guardado automático no debe impedir iniciar LIVE/REC.
        }
    }

    private static string StripSavedSourceFallbackTag(string label)
    {
        string clean = label.Trim();
        int idx = clean.IndexOf(SavedSourceFallbackTag, StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? clean[..idx].Trim() : clean;
    }

    private static void SelectComboString(ComboBox combo, string value)
    {
        if (combo.ItemsSource is not System.Collections.IEnumerable items) return;
        int idx = 0;
        foreach (object? item in items)
        {
            if (string.Equals(item as string, value, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = idx;
                return;
            }
            idx++;
        }
    }

    private NLStreamVideoSource SelectedVideoSource() => _streamVideoSourceType.SelectedIndex switch
    {
        0 => NLStreamVideoSource.VisionEngine,
        1 => NLStreamVideoSource.Desktop,
        2 => NLStreamVideoSource.Window,
        3 => NLStreamVideoSource.Camera,
        4 => NLStreamVideoSource.Custom,
        _ => NLStreamVideoSource.VisionEngine
    };

    private string CurrentVideoSourceSummary()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        string input = _streamVideoSourceInput.Text?.Trim() ?? "";
        string? label = null;
        if (_streamVideoSourceDevice.SelectedItem is NLStreamVideoSourceOption option &&
            kind != NLStreamVideoSource.Custom &&
            string.Equals(option.Input, input, StringComparison.OrdinalIgnoreCase))
        {
            label = StripSavedSourceFallbackTag(option.Label);
        }
        return NLStreamSettings.DescribeVideoSource(kind, input, label);
    }

    private bool IsDualScreenEnabled() => _streamDualScreenEnabled.IsChecked == true;

    private string SelectedDualLayout() => _streamDualLayoutSelector.SelectedIndex switch
    {
        1 => "pip-br",
        2 => "pip-bl",
        3 => "top-bottom",
        _ => "side-by-side"
    };

    private int SelectedDualPipScalePercent() => _streamDualPipSizeSelector.SelectedIndex switch
    {
        0 => 22,
        2 => 36,
        _ => 28
    };

    private NLStreamVideoSource SelectedSecondaryVideoSource() => _streamSecondarySourceType.SelectedIndex switch
    {
        1 => NLStreamVideoSource.Window,
        2 => NLStreamVideoSource.Camera,
        3 => NLStreamVideoSource.VisionEngine,
        _ => NLStreamVideoSource.Desktop
    };

    private string CurrentSecondaryVideoSourceInput()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        if (kind == NLStreamVideoSource.VisionEngine) return "";
        if (_streamSecondarySourceDevice.SelectedItem is NLStreamVideoSourceOption opt)
            return opt.Input.Trim();
        return _lastSecondaryInputs.TryGetValue(kind, out string? saved) ? saved : "";
    }

    private string CurrentSecondaryVideoSourceSummary()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        string input = CurrentSecondaryVideoSourceInput();
        string? label = null;
        if (_streamSecondarySourceDevice.SelectedItem is NLStreamVideoSourceOption opt &&
            string.Equals(opt.Input, input, StringComparison.OrdinalIgnoreCase))
            label = StripSavedSourceFallbackTag(opt.Label);
        return NLStreamSettings.DescribeVideoSource(kind, input, label);
    }

    private bool IsSecondaryWaylandPortalSelected()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window))
            return false;
        string input = CurrentSecondaryVideoSourceInput();
        return LinuxStreamCaptureProvider.IsWaylandPortalInput(input) || IsWaylandDesktopOrWindow(kind);
    }

    private static bool RequiresWaylandPortalForSource(NLStreamVideoSource kind, string? input)
    {
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window))
            return false;
        if (LinuxStreamCaptureProvider.IsWaylandPortalInput(input))
            return true;
        if (!OperatingSystem.IsLinux() || !LinuxStreamCaptureProvider.IsWaylandSession())
            return false;
        string clean = input?.Trim() ?? "";
        bool explicitX11 = kind == NLStreamVideoSource.Desktop
            ? clean.StartsWith(':')
            : clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return !explicitX11;
    }

    private bool TryGetSingleSourceFrame(
        NLStreamVideoSource source,
        LinuxStreamCaptureProvider? capture,
        ref long lastSequence,
        ref byte[]? rgbaBuffer,
        out int width,
        out int height,
        out bool updated)
    {
        if (source == NLStreamVideoSource.VisionEngine)
        {
            LinuxVisionRuntime? runtime = _host.VisionRuntime;
            if (runtime is null)
            {
                (width, height, updated) = (0, 0, false);
                return false;
            }
            return runtime.TryGetPreviewFrame(ref lastSequence, ref rgbaBuffer, out width, out height, out updated);
        }

        if (capture is null || !capture.IsRunning)
        {
            (width, height, updated) = (0, 0, false);
            return false;
        }
        return capture.TryGetLatestRgbaFrame(ref lastSequence, ref rgbaBuffer, out width, out height, out updated);
    }

    private bool TryGetActiveStreamFrame(ref long lastSequence, ref byte[]? rgbaBuffer, out int width, out int height, out bool updated)
    {
        NLStreamVideoSource primarySource = (NLStreamVideoSource)_activeStreamSourceKindInt;
        if (!_activeDualScreenEnabled)
        {
            return TryGetSingleSourceFrame(primarySource, _externalStreamCapture, ref lastSequence, ref rgbaBuffer, out width, out height, out updated);
        }

        NLStreamVideoSource secondarySource = (NLStreamVideoSource)_activeSecondarySourceKindInt;
        return _dualCompositor.TryGetComposedFrame(
            (ref long seq, ref byte[]? buf, out int w, out int h, out bool upd) =>
                TryGetSingleSourceFrame(primarySource, _externalStreamCapture, ref seq, ref buf, out w, out h, out upd),
            (ref long seq, ref byte[]? buf, out int w, out int h, out bool upd) =>
                TryGetSingleSourceFrame(secondarySource, _secondaryStreamCapture, ref seq, ref buf, out w, out h, out upd),
            _activeDualLayout,
            _activeDualPipScale,
            ref lastSequence,
            ref rgbaBuffer,
            out width,
            out height,
            out updated);
    }

    private bool IsWaylandDesktopOrWindow(NLStreamVideoSource kind) =>
        OperatingSystem.IsLinux() &&
        LinuxStreamCaptureProvider.IsWaylandSession() &&
        kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window;

    private bool IsWaylandPortalSelected()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window))
            return false;
        string input = _streamVideoSourceInput.Text?.Trim() ?? "";
        return LinuxStreamCaptureProvider.IsWaylandPortalInput(input) || IsWaylandDesktopOrWindow(kind);
    }

    private static bool RequiresWaylandPortalCapture(NLStreamSettings settings)
    {
        if (settings.VideoSource is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window))
            return false;
        if (LinuxStreamCaptureProvider.IsWaylandPortalInput(settings.VideoSourceInput))
            return true;
        if (!OperatingSystem.IsLinux() || !LinuxStreamCaptureProvider.IsWaylandSession())
            return false;
        string clean = settings.VideoSourceInput?.Trim() ?? "";
        bool explicitX11 = settings.VideoSource == NLStreamVideoSource.Desktop
            ? clean.StartsWith(':')
            : clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return !explicitX11;
    }

    private void RefreshDiscoveredAudioSources(bool announce)
    {
        _discoveredAudioSources = NLStreamingService.DiscoverAudioSources();
        PopulateAudioSourceControls();
        if (announce)
        {
            int outputs = _discoveredAudioSources.Count(a => a.IsMonitor);
            int inputs = _discoveredAudioSources.Count(a => !a.IsMonitor && !string.IsNullOrEmpty(a.DeviceId));
            SetMessage($"Audio actualizado: {outputs} salida(s) del PC y {inputs} micrófono(s).");
        }
    }

    private void PopulateAudioSourceControls()
    {
        string desiredOutput = _streamAudioDevice.Text?.Trim() ?? "";
        string desiredInput = _streamMicDevice.Text?.Trim() ?? "";

        var outputList = _discoveredAudioSources.Where(a => a.IsMonitor).ToList();
        if (outputList.Count == 0)
            outputList.Add(new NLStreamAudioSourceOption("", "Salida predeterminada del sistema", "Audio del sistema", IsMonitor: true));

        var inputList = _discoveredAudioSources.Where(a => !a.IsMonitor && !string.IsNullOrEmpty(a.DeviceId)).ToList();
        inputList.Add(new NLStreamAudioSourceOption("", "Micrófono predeterminado del sistema", "Entrada predeterminada"));

        int outIdx = ResolveAudioListIndex(outputList, desiredOutput, preferDefaultMonitor: true);
        int inIdx = ResolveAudioListIndex(inputList, desiredInput, preferDefaultMonitor: false);

        _syncingAudioSourceUi = true;
        try
        {
            _streamAudioOutputSelector.ItemsSource = outputList;
            _streamAudioOutputSelector.SelectedIndex = outIdx;
            if (outIdx >= 0 && outIdx < outputList.Count)
                _streamAudioDevice.Text = outputList[outIdx].DeviceId;

            _streamAudioInputSelector.ItemsSource = inputList;
            _streamAudioInputSelector.SelectedIndex = inIdx;
            if (inIdx >= 0 && inIdx < inputList.Count)
                _streamMicDevice.Text = inputList[inIdx].DeviceId;
        }
        finally
        {
            _syncingAudioSourceUi = false;
        }
        UpdateAudioSelectorEnabledState();
    }

    private static int ResolveAudioListIndex(
        List<NLStreamAudioSourceOption> list,
        string desiredDeviceId,
        bool preferDefaultMonitor)
    {
        if (!string.IsNullOrEmpty(desiredDeviceId))
        {
            int exact = list.FindIndex(a => string.Equals(a.DeviceId, desiredDeviceId, StringComparison.OrdinalIgnoreCase));
            if (exact >= 0) return exact;
            list.Add(new NLStreamAudioSourceOption(
                desiredDeviceId,
                $"{desiredDeviceId}{SavedSourceFallbackTag}",
                "Dispositivo guardado"));
            return list.Count - 1;
        }

        if (preferDefaultMonitor)
        {
            int defMon = list.FindIndex(a => a.IsDefaultSinkMonitor);
            if (defMon >= 0) return defMon;
            int activeMon = list.FindIndex(a => a.IsRunning);
            if (activeMon >= 0) return activeMon;
        }
        else
        {
            int activeMic = list.FindIndex(a => a.IsRunning);
            if (activeMic >= 0) return activeMic;
        }
        return list.Count > 0 ? 0 : -1;
    }

    private void OnAudioOutputChanged()
    {
        if (_syncingAudioSourceUi) return;
        if (_streamAudioOutputSelector.SelectedItem is NLStreamAudioSourceOption option)
        {
            _syncingAudioSourceUi = true;
            try { _streamAudioDevice.Text = option.DeviceId; }
            finally { _syncingAudioSourceUi = false; }
            UpdateAudioSummaryHint();
        }
    }

    private void OnAudioInputChanged()
    {
        if (_syncingAudioSourceUi) return;
        if (_streamAudioInputSelector.SelectedItem is NLStreamAudioSourceOption option)
        {
            _syncingAudioSourceUi = true;
            try { _streamMicDevice.Text = option.DeviceId; }
            finally { _syncingAudioSourceUi = false; }
            UpdateAudioSummaryHint();
        }
    }

    private void SyncAudioOutputSelectorFromText(string deviceId)
    {
        SyncAudioCombo(_streamAudioOutputSelector, deviceId);
        UpdateAudioSummaryHint();
    }

    private void SyncAudioInputSelectorFromText(string deviceId)
    {
        SyncAudioCombo(_streamAudioInputSelector, deviceId);
        UpdateAudioSummaryHint();
    }

    private void SyncAudioCombo(ComboBox combo, string deviceId)
    {
        if (combo.ItemsSource is not IEnumerable<NLStreamAudioSourceOption> items)
            return;
        int idx = 0;
        foreach (NLStreamAudioSourceOption item in items)
        {
            if (string.Equals(item.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase))
            {
                _syncingAudioSourceUi = true;
                try { combo.SelectedIndex = idx; }
                finally { _syncingAudioSourceUi = false; }
                return;
            }
            idx++;
        }
    }

    private void UpdateAudioSelectorEnabledState()
    {
        _streamAudioOutputSelector.IsEnabled = _streamAudioEnabled.IsChecked == true;
        _streamAudioInputSelector.IsEnabled = _streamMicEnabled.IsChecked == true;
        UpdateAudioSummaryHint();
    }

    private void UpdateAudioSummaryHint()
    {
        bool sysOn = _streamAudioEnabled.IsChecked == true;
        bool micOn = _streamMicEnabled.IsChecked == true;
        string outName = (_streamAudioOutputSelector.SelectedItem as NLStreamAudioSourceOption)?.Label ?? "Audio del PC";
        string inName = (_streamAudioInputSelector.SelectedItem as NLStreamAudioSourceOption)?.Label ?? "Micrófono";

        _streamAudioSourceHint.Text = (sysOn, micOn) switch
        {
            (true, true) => $"Capturando ambos: {outName} + {inName}.",
            (true, false) => $"Capturando sonido del PC: {outName}.",
            (false, true) => $"Capturando micrófono: {inName}.",
            _ => "Audio desactivado (solo video). Activa el sonido del PC o tu micrófono arriba."
        };
    }

    private void RefreshDiscoveredVideoSources(bool announce)
    {
        LinuxVisionRuntime? runtime = _host.VisionRuntime;
        bool veActive = runtime?.IsStreaming == true;
        string? veDetail = veActive && runtime!.VideoWidth > 0 && runtime.VideoHeight > 0
            ? $"{runtime.VideoWidth}×{runtime.VideoHeight} · activo"
            : null;
        _discoveredVideoSources = NLStreamingService.DiscoverVideoSources(veActive, veDetail);
        PopulateVideoSourceControls();
        PopulateSecondaryVideoSourceControls();
        if (announce)
        {
            int cams = _discoveredVideoSources.Count(s => s.Kind == NLStreamVideoSource.Camera);
            int displays = _discoveredVideoSources.Count(s => s.Kind == NLStreamVideoSource.Desktop);
            int windows = _discoveredVideoSources.Count(s => s.Kind == NLStreamVideoSource.Window);
            SetMessage($"Fuentes de video actualizadas: {displays} pantalla(s), {cams} cámara(s), {windows} ventana(s).");
        }
    }

    private void OnDualScreenToggled()
    {
        SyncDualScreenStateFromUi();
        if (!IsDualScreenEnabled())
        {
            if (!_streaming.IsLive && !_streaming.IsRecording)
                DisposeSecondaryStreamCapture();
        }
        else
        {
            SyncSecondaryCaptureForSelection();
        }
        UpdateSecondaryPreviewActionButtons();
        UpdateStreamingPreview();
    }

    private void OnDualScreenLayoutChanged()
    {
        SyncDualScreenStateFromUi();
        UpdateStreamingPreview();
    }

    private void SyncDualScreenStateFromUi()
    {
        bool enabled = IsDualScreenEnabled();
        string layout = SelectedDualLayout();
        int pipScale = SelectedDualPipScalePercent();
        _streamDualScreenPanel.IsVisible = enabled;
        _streamDualPipSizeSelector.IsVisible = layout is "pip-br" or "pip-bl";
        _activeDualScreenEnabled = enabled;
        _activeDualLayout = layout;
        _activeDualPipScale = pipScale;
        _activeSecondarySourceKindInt = (int)SelectedSecondaryVideoSource();
        UpdateDualScreenHint();
    }

    private void UpdateDualScreenHint()
    {
        string layoutName = SelectedDualLayout() switch
        {
            "pip-br" => "Recuadro abajo derecha",
            "pip-bl" => "Recuadro abajo izquierda",
            "top-bottom" => "Arriba y abajo",
            _ => "Lado a lado"
        };
        _streamDualScreenHint.Text = $"Diseño: {layoutName} · {CurrentVideoSourceSummary()} + {CurrentSecondaryVideoSourceSummary()}.";
    }

    private void SwapDualScreenSources()
    {
        if (!IsDualScreenEnabled()) return;
        NLStreamVideoSource primaryKind = SelectedVideoSource();
        NLStreamVideoSource secondaryKind = SelectedSecondaryVideoSource();
        if (primaryKind == NLStreamVideoSource.Custom)
        {
            SetMessage("Intercambiar funciona entre Pantalla, Ventana, Cámara y Teléfono.", "OrangeBrush");
            return;
        }

        string primaryInput = _streamVideoSourceInput.Text?.Trim() ?? "";
        string secondaryInput = CurrentSecondaryVideoSourceInput();

        (_externalStreamCapture, _secondaryStreamCapture) = (_secondaryStreamCapture, _externalStreamCapture);
        _dualCompositor.Reset();

        _syncingVideoSourceUi = true;
        _syncingSecondarySourceUi = true;
        try
        {
            _lastSourceInputs[secondaryKind] = secondaryInput;
            _lastSecondaryInputs[primaryKind] = primaryInput;

            _streamVideoSourceType.SelectedIndex = secondaryKind switch
            {
                NLStreamVideoSource.VisionEngine => 0,
                NLStreamVideoSource.Desktop => 1,
                NLStreamVideoSource.Window => 2,
                NLStreamVideoSource.Camera => 3,
                _ => 1
            };
            _streamSecondarySourceType.SelectedIndex = primaryKind switch
            {
                NLStreamVideoSource.Window => 1,
                NLStreamVideoSource.Camera => 2,
                NLStreamVideoSource.VisionEngine => 3,
                _ => 0
            };
            _currentVideoSourceKind = secondaryKind;
            _currentSecondarySourceKind = primaryKind;
            _activeStreamSourceKindInt = (int)secondaryKind;
            _activeSecondarySourceKindInt = (int)primaryKind;
        }
        finally
        {
            _syncingVideoSourceUi = false;
            _syncingSecondarySourceUi = false;
        }

        PopulateVideoSourceControls();
        PopulateSecondaryVideoSourceControls();
        UpdateExternalPreviewActionButtons();
        UpdateSecondaryPreviewActionButtons();
        UpdateDualScreenHint();
        UpdateStreamingPreview();
    }

    private void OnSecondarySourceTypeChanged()
    {
        if (_syncingSecondarySourceUi) return;
        _currentSecondarySourceKind = SelectedSecondaryVideoSource();
        if (!_streaming.IsLive && !_streaming.IsRecording)
            _activeSecondarySourceKindInt = (int)_currentSecondarySourceKind;
        PopulateSecondaryVideoSourceControls();
        SyncSecondaryCaptureForSelection();
        UpdateDualScreenHint();
        UpdateStreamingPreview();
    }

    private void OnSecondarySourceDeviceChanged()
    {
        if (_syncingSecondarySourceUi) return;
        if (_streamSecondarySourceDevice.SelectedItem is NLStreamVideoSourceOption option)
        {
            _lastSecondaryInputs[option.Kind] = option.Input;
            _lastSecondaryLabels[option.Kind] = StripSavedSourceFallbackTag(option.Label);
        }
        SyncSecondaryCaptureForSelection();
        UpdateDualScreenHint();
        UpdateStreamingPreview();
    }

    private void PopulateSecondaryVideoSourceControls()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        _currentSecondarySourceKind = kind;
        if (!_streaming.IsLive && !_streaming.IsRecording)
            _activeSecondarySourceKindInt = (int)kind;

        bool isWaylandPortalKind = IsWaylandDesktopOrWindow(kind);
        var matching = _discoveredVideoSources.Where(o => o.Kind == kind).ToList();
        if (isWaylandPortalKind)
        {
            string portalInput = kind == NLStreamVideoSource.Window
                ? LinuxStreamCaptureProvider.WaylandPortalWindowInput
                : LinuxStreamCaptureProvider.WaylandPortalMonitorInput;
            if (!matching.Any(o => string.Equals(o.Input, portalInput, StringComparison.OrdinalIgnoreCase)))
            {
                matching.Insert(0, new NLStreamVideoSourceOption(
                    kind,
                    portalInput,
                    kind == NLStreamVideoSource.Window ? "2.ª Ventana (Portal)" : "2.º Monitor / Pantalla (Portal)",
                    "Portal del sistema"));
            }
        }

        string desiredInput = _lastSecondaryInputs.TryGetValue(kind, out string? remembered) ? remembered : "";
        _syncingSecondarySourceUi = true;
        try
        {
            bool showPicker = kind != NLStreamVideoSource.VisionEngine && !isWaylandPortalKind;
            _streamSecondaryDeviceRow.IsVisible = showPicker;
            if (matching.Count > 0)
            {
                int idx = !string.IsNullOrWhiteSpace(desiredInput)
                    ? matching.FindIndex(o => string.Equals(o.Input, desiredInput, StringComparison.OrdinalIgnoreCase))
                    : -1;
                // En X11 con varios monitores, preseleccionar el 2.º monitor si el 1.º ya está en la fuente principal.
                if (idx < 0 && kind == NLStreamVideoSource.Desktop && matching.Count > 1 && SelectedVideoSource() == NLStreamVideoSource.Desktop)
                {
                    string primaryInput = _streamVideoSourceInput.Text?.Trim() ?? "";
                    int other = matching.FindIndex(o => !string.Equals(o.Input, primaryInput, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(o.Input));
                    idx = other >= 0 ? other : 0;
                }
                if (idx < 0) idx = 0;

                _streamSecondarySourceDevice.ItemsSource = matching;
                _streamSecondarySourceDevice.SelectedIndex = idx;
                _lastSecondaryInputs[kind] = matching[idx].Input;
                _lastSecondaryLabels[kind] = StripSavedSourceFallbackTag(matching[idx].Label);
            }
            else
            {
                _streamSecondarySourceDevice.ItemsSource = matching;
                _streamSecondarySourceDevice.SelectedIndex = -1;
            }
            UpdateSecondaryPreviewActionButtons();
            UpdateDualScreenHint();
        }
        finally
        {
            _syncingSecondarySourceUi = false;
        }
    }

    private void UpdateSecondaryPreviewActionButtons()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        bool supportsCapture = kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera;
        _streamSecondaryPreviewActionRow.IsVisible = supportsCapture;
        if (!supportsCapture) return;

        bool waylandPortal = IsSecondaryWaylandPortalSelected();
        bool running = _secondaryStreamCapture?.IsRunning == true;
        bool runningMatches = running && _secondaryStreamCapture!.SourceKind == kind;

        if (_secondaryCaptureStarting)
        {
            _streamSelectSecondaryPreviewButton.Content = "⌛ Eligiendo 2.ª…";
            _streamSelectSecondaryPreviewButton.IsEnabled = false;
            _streamStopSecondaryPreviewButton.IsVisible = false;
            return;
        }

        _streamSelectSecondaryPreviewButton.IsEnabled = true;
        if (waylandPortal)
        {
            string target = kind == NLStreamVideoSource.Window ? "2.ª ventana" : "2.ª pantalla";
            _streamSelectSecondaryPreviewButton.Content = runningMatches
                ? $"↻ Cambiar {target}"
                : $"Elegir {target} / Vista previa";
            _streamStopSecondaryPreviewButton.IsVisible = runningMatches && !_streaming.IsLive && !_streaming.IsRecording;
        }
        else
        {
            _streamSelectSecondaryPreviewButton.Content = runningMatches
                ? "↻ Reiniciar 2.ª vista previa"
                : "▶ Ver 2.ª vista previa";
            _streamStopSecondaryPreviewButton.IsVisible = runningMatches && !_streaming.IsLive && !_streaming.IsRecording;
        }
    }

    private void SyncSecondaryCaptureForSelection()
    {
        if (!IsDualScreenEnabled() || _streaming.IsLive || _streaming.IsRecording)
        {
            UpdateSecondaryPreviewActionButtons();
            return;
        }

        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        if (kind == NLStreamVideoSource.VisionEngine)
        {
            DisposeSecondaryStreamCapture();
            UpdateSecondaryPreviewActionButtons();
            return;
        }

        string input = CurrentSecondaryVideoSourceInput();
        bool sameActive = _secondaryStreamCapture is { IsRunning: true } active &&
                          active.SourceKind == kind &&
                          (active.IsWaylandPortal && IsSecondaryWaylandPortalSelected() ||
                           string.Equals(active.SourceInput, input, StringComparison.OrdinalIgnoreCase));
        if (sameActive)
        {
            UpdateSecondaryPreviewActionButtons();
            return;
        }

        DisposeSecondaryStreamCapture();
        if (_isStreamingPageVisible && !IsSecondaryWaylandPortalSelected())
            StartFfmpegSecondaryPreview(kind, input, fps: 15);
        UpdateSecondaryPreviewActionButtons();
    }

    private void StartFfmpegSecondaryPreview(NLStreamVideoSource kind, string input, int fps = 15)
    {
        if (kind == NLStreamVideoSource.Camera && SelectedVideoSource() == NLStreamVideoSource.Camera &&
            string.Equals(input, _streamVideoSourceInput.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase))
        {
            _secondaryCaptureLastError = "La cámara ya está en uso como fuente principal.";
            SetMessage(_secondaryCaptureLastError, "OrangeBrush");
            return;
        }

        DisposeSecondaryStreamCapture();
        _secondaryCaptureLastError = null;
        try
        {
            var capture = LinuxStreamCaptureProvider.StartFfmpegCapture(kind, input, targetWidth: 1280, targetHeight: 720, fps: fps);
            AttachSecondaryCapture(capture);
            _activeSecondarySourceKindInt = (int)kind;
        }
        catch (Exception ex)
        {
            _secondaryCaptureLastError = ex.Message;
            SetMessage("2.ª pantalla: " + ex.Message, "OrangeBrush");
        }
        finally
        {
            UpdateSecondaryPreviewActionButtons();
        }
    }

    private void AttachSecondaryCapture(LinuxStreamCaptureProvider capture)
    {
        _secondaryStreamCapture = capture;
        _secondaryCaptureLastError = null;
        capture.Faulted += reason => Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_secondaryStreamCapture, capture))
                return;
            _secondaryCaptureLastError = reason;
            SetMessage("2.ª pantalla detenida: " + reason, "OrangeBrush");
            DisposeSecondaryStreamCapture();
            UpdateSecondaryPreviewActionButtons();
            UpdateStreamingPreview();
        });
    }

    private async Task TriggerSecondaryCapturePreviewAsync()
    {
        NLStreamVideoSource kind = SelectedSecondaryVideoSource();
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera))
            return;

        if (IsSecondaryWaylandPortalSelected())
        {
            int fps = Math.Clamp(ParsePositive(_streamFps.Text, 30), 1, 60);
            try
            {
                await StartSecondaryWaylandPortalCaptureAsync(kind, fps, forceRepick: true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _secondaryCaptureLastError = ex.Message;
                SetMessage("2.ª pantalla: " + ex.Message, "OrangeBrush");
            }
            finally
            {
                UpdateSecondaryPreviewActionButtons();
                UpdateStreamingPreview();
            }
            return;
        }

        StartFfmpegSecondaryPreview(kind, CurrentSecondaryVideoSourceInput(), fps: Math.Clamp(ParsePositive(_streamFps.Text, 30), 1, 60));
        UpdateStreamingPreview();
    }

    private async Task<LinuxStreamCaptureProvider> StartSecondaryWaylandPortalCaptureAsync(
        NLStreamVideoSource kind,
        int fps,
        bool forceRepick)
    {
        if (!forceRepick &&
            _secondaryStreamCapture is { IsRunning: true, IsWaylandPortal: true } active &&
            active.SourceKind == kind)
        {
            return active;
        }

        if (_secondaryCaptureStarting)
            throw new InvalidOperationException("Ya hay una selección de 2.ª pantalla abierta.");

        _secondaryCaptureStarting = true;
        _secondaryCaptureLastError = null;
        UpdateSecondaryPreviewActionButtons();
        UpdateStreamingPreview();

        CancellationTokenSource cts = new();
        Interlocked.Exchange(ref _secondaryPortalStartCts, cts)?.Dispose();

        try
        {
            SetMessage(kind == NLStreamVideoSource.Window
                ? "Elige la 2.ª ventana en el diálogo del sistema…"
                : "Elige el 2.º monitor o pantalla en el diálogo del sistema…");

            LinuxStreamCaptureProvider nextCapture = await LinuxStreamCaptureProvider.StartWaylandPortalAsync(kind, fps, cts.Token);
            DisposeSecondaryStreamCapture(cancelPendingPortal: false);
            AttachSecondaryCapture(nextCapture);
            _activeSecondarySourceKindInt = (int)kind;

            await nextCapture.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5), cts.Token);
            SetMessage($"2.ª pantalla activa ({nextCapture.Width}×{nextCapture.Height}).");
            return nextCapture;
        }
        finally
        {
            _secondaryCaptureStarting = false;
            if (ReferenceEquals(_secondaryPortalStartCts, cts))
                _secondaryPortalStartCts = null;
            cts.Dispose();
            UpdateSecondaryPreviewActionButtons();
            UpdateStreamingPreview();
        }
    }

    private void StopSecondaryPreviewByUser()
    {
        if (_streaming.IsLive || _streaming.IsRecording)
        {
            SetMessage("Detén LIVE y REC antes de cerrar la 2.ª pantalla.", "OrangeBrush");
            return;
        }
        DisposeSecondaryStreamCapture();
        UpdateSecondaryPreviewActionButtons();
        UpdateStreamingPreview();
    }

    private void DisposeSecondaryStreamCapture(bool cancelPendingPortal = true)
    {
        if (cancelPendingPortal)
        {
            CancellationTokenSource? pending = Interlocked.Exchange(ref _secondaryPortalStartCts, null);
            if (pending is not null)
            {
                try { pending.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        LinuxStreamCaptureProvider? capture = Interlocked.Exchange(ref _secondaryStreamCapture, null);
        if (capture is not null)
        {
            try { capture.Dispose(); } catch { }
        }
    }

    private async Task EnsureDualScreenCapturesReadyAsync(NLStreamSettings settings)
    {
        if (settings.VideoSource == NLStreamVideoSource.Custom)
            throw new InvalidOperationException("Para doble pantalla elige Pantalla, Ventana, Cámara o Teléfono como fuente principal.");

        if (settings.VideoSource == NLStreamVideoSource.Camera &&
            settings.SecondaryVideoSource == NLStreamVideoSource.Camera &&
            string.Equals(settings.VideoSourceInput, settings.SecondaryVideoSourceInput, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("No puedes usar la misma cámara como pantalla 1 y pantalla 2 a la vez.");
        }

        int fps = Math.Clamp(settings.Fps, 1, 60);

        // 1. Fuente principal
        if (RequiresWaylandPortalForSource(settings.VideoSource, settings.VideoSourceInput))
        {
            await EnsureWaylandPortalCaptureReadyAsync(settings);
        }
        else if (settings.VideoSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera)
        {
            if (_externalStreamCapture is not { IsRunning: true } activePrimary || activePrimary.SourceKind != settings.VideoSource)
            {
                var cap = LinuxStreamCaptureProvider.StartFfmpegCapture(settings.VideoSource, settings.VideoSourceInput, 1280, 720, fps);
                DisposeExternalStreamCapture();
                AttachExternalCapture(cap);
                await cap.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5));
            }
        }

        // 2. Segunda fuente
        if (RequiresWaylandPortalForSource(settings.SecondaryVideoSource, settings.SecondaryVideoSourceInput))
        {
            LinuxStreamCaptureProvider second = await StartSecondaryWaylandPortalCaptureAsync(
                settings.SecondaryVideoSource, fps, forceRepick: false);
            if (!second.HasFrame)
                await second.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5));
        }
        else if (settings.SecondaryVideoSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera)
        {
            if (_secondaryStreamCapture is not { IsRunning: true } activeSecondary || activeSecondary.SourceKind != settings.SecondaryVideoSource)
            {
                var cap = LinuxStreamCaptureProvider.StartFfmpegCapture(settings.SecondaryVideoSource, settings.SecondaryVideoSourceInput, 1280, 720, fps);
                DisposeSecondaryStreamCapture();
                AttachSecondaryCapture(cap);
                await cap.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    private void OnVideoSourceTypeChanged()
    {
        if (!_syncingVideoSourceUi && _currentVideoSourceKind != NLStreamVideoSource.VisionEngine)
            _lastSourceInputs[_currentVideoSourceKind] = _streamVideoSourceInput.Text?.Trim() ?? "";
        _currentVideoSourceKind = SelectedVideoSource();
        if (!_streaming.IsLive && !_streaming.IsRecording)
            _activeStreamSourceKindInt = (int)_currentVideoSourceKind;
        PopulateVideoSourceControls();
        SyncExternalCaptureForSelection();
        UpdateStreamingPreview();
    }

    private void OnVideoSourceDeviceChanged()
    {
        if (_syncingVideoSourceUi) return;
        if (_streamVideoSourceDevice.SelectedItem is NLStreamVideoSourceOption option)
        {
            _lastSourceInputs[option.Kind] = option.Input;
            _lastSourceLabels[option.Kind] = StripSavedSourceFallbackTag(option.Label);
            _syncingVideoSourceUi = true;
            try
            {
                _streamVideoSourceInput.Text = option.Input;
            }
            finally
            {
                _syncingVideoSourceUi = false;
            }
            UpdateVideoSourceHint(option.Kind, option.Detail);
        }
        SyncExternalCaptureForSelection();
        UpdateStreamingPreview();
    }

    private void PopulateVideoSourceControls()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        _currentVideoSourceKind = kind;
        if (!_streaming.IsLive && !_streaming.IsRecording)
            _activeStreamSourceKindInt = (int)kind;
        bool isWaylandPortalKind = IsWaylandDesktopOrWindow(kind);
        var matching = _discoveredVideoSources.Where(o => o.Kind == kind).ToList();
        if (isWaylandPortalKind)
        {
            string portalInput = kind == NLStreamVideoSource.Window
                ? LinuxStreamCaptureProvider.WaylandPortalWindowInput
                : LinuxStreamCaptureProvider.WaylandPortalMonitorInput;
            if (!matching.Any(o => string.Equals(o.Input, portalInput, StringComparison.OrdinalIgnoreCase)))
            {
                matching.Insert(0, new NLStreamVideoSourceOption(
                    kind,
                    portalInput,
                    kind == NLStreamVideoSource.Window
                        ? "Ventana de aplicación (Portal Wayland)"
                        : "Monitor / Pantalla (Portal Wayland)",
                    "xdg-desktop-portal · PipeWire"));
            }
        }

        string desiredInput = _lastSourceInputs.TryGetValue(kind, out string? rememberedInput)
            ? rememberedInput
            : (_streamVideoSourceInput.Text?.Trim() ?? "");
        string desiredLabel = _lastSourceLabels.TryGetValue(kind, out string? rememberedLabel)
            ? rememberedLabel
            : "";

        _syncingVideoSourceUi = true;
        try
        {
            bool showDevicePicker = kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Camera or NLStreamVideoSource.Window;
            _streamVideoSourceDeviceRow.IsVisible = showDevicePicker;

            if (showDevicePicker)
            {
                int idx = matching.FindIndex(o => string.Equals(o.Input, desiredInput, StringComparison.OrdinalIgnoreCase));

                if (idx < 0 && kind == NLStreamVideoSource.Window && !string.IsNullOrWhiteSpace(desiredInput))
                {
                    NLStreamVideoSourceOption? resolved = NLStreamingService.ResolveLinuxWindowInput(
                        desiredInput,
                        desiredLabel,
                        matching);
                    if (resolved is not null)
                    {
                        idx = matching.FindIndex(o => string.Equals(o.Input, resolved.Input, StringComparison.OrdinalIgnoreCase));
                        desiredInput = resolved.Input;
                        desiredLabel = resolved.Label;
                        _lastSourceInputs[kind] = resolved.Input;
                        _lastSourceLabels[kind] = resolved.Label;
                    }
                }

                if (idx < 0 && isWaylandPortalKind && matching.Count > 0)
                {
                    idx = 0;
                }
                else if (idx < 0 && !string.IsNullOrWhiteSpace(desiredInput))
                {
                    string baseLabel = !string.IsNullOrWhiteSpace(desiredLabel)
                        ? StripSavedSourceFallbackTag(desiredLabel)
                        : NLStreamSettings.DescribeVideoSource(kind, desiredInput);
                    matching.Add(new NLStreamVideoSourceOption(
                        kind,
                        desiredInput,
                        baseLabel + SavedSourceFallbackTag,
                        "Selección guardada (no detectada actualmente)"));
                    idx = matching.Count - 1;
                }
                else if (idx < 0 && matching.Count > 0)
                {
                    idx = 0;
                }

                _streamVideoSourceDevice.ItemsSource = matching;
                _streamVideoSourceDevice.SelectedIndex = idx;
                if (idx >= 0 && idx < matching.Count)
                {
                    _streamVideoSourceInput.Text = matching[idx].Input;
                    _lastSourceInputs[kind] = matching[idx].Input;
                }
                else if (kind == NLStreamVideoSource.Camera && string.IsNullOrWhiteSpace(desiredInput) && OperatingSystem.IsLinux())
                {
                    _streamVideoSourceInput.Text = "/dev/video0";
                }
                else
                {
                    _streamVideoSourceInput.Text = desiredInput;
                }
            }

            switch (kind)
            {
                case NLStreamVideoSource.VisionEngine:
                    _streamVideoSourceDeviceRow.IsVisible = false;
                    _streamVideoSourceInputPanel.IsVisible = false;
                    _streamVideoSourceInput.Text = "";
                    break;
                case NLStreamVideoSource.Desktop:
                    _streamVideoSourceDeviceRow.IsVisible = !isWaylandPortalKind;
                    _streamVideoSourceInputPanel.IsVisible = !isWaylandPortalKind && matching.Count == 0;
                    _streamVideoSourceInputLabel.Text = OperatingSystem.IsMacOS()
                        ? "Pantalla (vacío = principal)"
                        : "Región de pantalla opcional";
                    _streamVideoSourceInput.Watermark = OperatingSystem.IsMacOS() ? "1" : ":0.0";
                    break;
                case NLStreamVideoSource.Window:
                    _streamVideoSourceDeviceRow.IsVisible = !isWaylandPortalKind;
                    _streamVideoSourceInputPanel.IsVisible = !isWaylandPortalKind && matching.Count == 0;
                    _streamVideoSourceInputLabel.Text = "ID de ventana";
                    _streamVideoSourceInput.Watermark = "0x04000003";
                    break;
                case NLStreamVideoSource.Camera:
                    _streamVideoSourceDeviceRow.IsVisible = true;
                    _streamVideoSourceInputPanel.IsVisible = matching.Count == 0;
                    _streamVideoSourceInputLabel.Text = "Dispositivo de cámara";
                    _streamVideoSourceInput.Watermark = OperatingSystem.IsMacOS() ? "0" : "/dev/video0";
                    break;
                case NLStreamVideoSource.Custom:
                    _streamVideoSourceDeviceRow.IsVisible = false;
                    _streamVideoSourceInputPanel.IsVisible = true;
                    _streamVideoSourceInputLabel.Text = "Enlace de video o ruta de archivo";
                    _streamVideoSourceInput.Watermark = "rtsp://... o /ruta/video.mp4";
                    _streamVideoSourceInput.Text = desiredInput;
                    break;
            }

            string? detail = (_streamVideoSourceDevice.SelectedItem as NLStreamVideoSourceOption)?.Detail
                ?? matching.FirstOrDefault()?.Detail;
            UpdateVideoSourceHint(kind, detail);
            UpdateExternalPreviewActionButtons();
        }
        finally
        {
            _syncingVideoSourceUi = false;
        }
    }

    private void UpdateVideoSourceHint(NLStreamVideoSource kind, string? detail)
    {
        bool waylandPortal = IsWaylandDesktopOrWindow(kind);
        _streamVideoSourceHint.Text = kind switch
        {
            NLStreamVideoSource.VisionEngine => _host.VisionRuntime?.IsStreaming == true
                ? "Teléfono conectado: se usará su pantalla directamente."
                : "Abre VER PANTALLA en VisionEngine para usar el video del teléfono.",
            NLStreamVideoSource.Desktop => waylandPortal
                ? "Pulsa el botón para elegir qué monitor compartir. Se usará en vista previa, en vivo y grabación."
                : "Captura tu pantalla completa o el monitor elegido.",
            NLStreamVideoSource.Window => waylandPortal
                ? "Pulsa el botón para elegir qué ventana compartir."
                : "Elige una ventana abierta de la lista.",
            NLStreamVideoSource.Camera => "Usa una cámara web o capturadora conectada a tu PC.",
            NLStreamVideoSource.Custom => "Pega un enlace de video en red o la ruta de un archivo local.",
            _ => ""
        };
    }

    private void UpdateExternalPreviewActionButtons()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        bool supportsExternalPreview = kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera;
        _streamPreviewActionRow.IsVisible = supportsExternalPreview;
        if (!supportsExternalPreview)
            return;

        bool waylandPortal = IsWaylandPortalSelected();
        bool running = _externalStreamCapture?.IsRunning == true;
        bool runningMatches = running && _externalStreamCapture!.SourceKind == kind;

        if (_externalCaptureStarting)
        {
            _streamSelectPreviewButton.Content = "⌛ Eligiendo…";
            _streamSelectPreviewButton.IsEnabled = false;
            _streamStopPreviewButton.IsVisible = false;
            return;
        }

        _streamSelectPreviewButton.IsEnabled = true;
        if (waylandPortal)
        {
            string target = kind == NLStreamVideoSource.Window ? "ventana" : "pantalla";
            _streamSelectPreviewButton.Content = runningMatches
                ? $"↻ Cambiar {target}"
                : $"Elegir {target} / Vista previa";
            _streamStopPreviewButton.IsVisible = runningMatches && !_streaming.IsLive && !_streaming.IsRecording;
        }
        else
        {
            _streamSelectPreviewButton.Content = runningMatches
                ? "↻ Reiniciar vista previa"
                : "▶ Ver vista previa";
            _streamStopPreviewButton.IsVisible = runningMatches && !_streaming.IsLive && !_streaming.IsRecording;
        }
    }

    private void SyncExternalCaptureForSelection()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        bool streamingActive = _streaming.IsLive || _streaming.IsRecording;
        if (streamingActive)
        {
            UpdateExternalPreviewActionButtons();
            return;
        }

        if (kind is NLStreamVideoSource.VisionEngine or NLStreamVideoSource.Custom)
        {
            DisposeExternalStreamCapture();
            UpdateExternalPreviewActionButtons();
            return;
        }

        string currentInput = _streamVideoSourceInput.Text?.Trim() ?? "";
        bool sameActive = _externalStreamCapture is { IsRunning: true } active &&
                          active.SourceKind == kind &&
                          (active.IsWaylandPortal && IsWaylandPortalSelected() ||
                           string.Equals(active.SourceInput, currentInput, StringComparison.OrdinalIgnoreCase));
        if (sameActive)
        {
            UpdateExternalPreviewActionButtons();
            return;
        }

        DisposeExternalStreamCapture();
        if (_isStreamingPageVisible)
            StartAutoExternalPreviewIfEligible();
        UpdateExternalPreviewActionButtons();
    }

    private void StartAutoExternalPreviewIfEligible()
    {
        if (!OperatingSystem.IsLinux() || !_isStreamingPageVisible || _externalCaptureStarting)
            return;
        if (_streaming.IsLive || _streaming.IsRecording)
            return;

        NLStreamVideoSource kind = SelectedVideoSource();
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera))
            return;

        // En Wayland, el portal del sistema abre un diálogo modal: se dispara bajo demanda
        // (botón Seleccionar / Vista previa, Detectar o al iniciar LIVE/REC).
        if (IsWaylandPortalSelected())
            return;

        string input = _streamVideoSourceInput.Text?.Trim() ?? "";
        if (kind == NLStreamVideoSource.Window && string.IsNullOrWhiteSpace(input))
            return;

        if (_externalStreamCapture is { IsRunning: true } existing &&
            existing.SourceKind == kind &&
            string.Equals(existing.SourceInput, input, StringComparison.OrdinalIgnoreCase))
            return;

        StartFfmpegExternalPreview(kind, input);
    }

    private void StartFfmpegExternalPreview(NLStreamVideoSource kind, string input)
    {
        DisposeExternalStreamCapture();
        _externalCaptureLastError = null;
        try
        {
            var capture = LinuxStreamCaptureProvider.StartFfmpegCapture(kind, input, targetWidth: 1280, targetHeight: 720, fps: 15);
            AttachExternalCapture(capture);
            _activeStreamSourceKindInt = (int)kind;
        }
        catch (Exception ex)
        {
            _externalCaptureLastError = ex.Message;
            SetMessage("Vista previa: " + ex.Message, "#fbbf24");
        }
        finally
        {
            UpdateExternalPreviewActionButtons();
        }
    }

    private void AttachExternalCapture(LinuxStreamCaptureProvider capture)
    {
        _externalStreamCapture = capture;
        _externalCaptureLastError = null;
        capture.Faulted += reason => Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_externalStreamCapture, capture))
                return;
            _externalCaptureLastError = reason;
            SetMessage("Captura de video detenida: " + reason, "#fbbf24");
            DisposeExternalStreamCapture();
            UpdateExternalPreviewActionButtons();
            UpdateStreamingPreview();
        });
    }

    private async Task TriggerExternalCapturePreviewAsync()
    {
        NLStreamVideoSource kind = SelectedVideoSource();
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera))
            return;

        if (IsWaylandPortalSelected())
        {
            int fps = Math.Clamp(ParsePositive(_streamFps.Text, 30), 1, 60);
            try
            {
                await StartWaylandPortalCaptureAsync(kind, fps, forceRepick: true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                _externalCaptureLastError = ex.Message;
                SetMessage("Portal Wayland: " + ex.Message, "#fbbf24");
            }
            finally
            {
                UpdateExternalPreviewActionButtons();
                UpdateStreamingPreview();
            }
            return;
        }

        if (kind == NLStreamVideoSource.Camera && (_streaming.IsLive || _streaming.IsRecording))
        {
            SetMessage("La cámara V4L2 está en uso exclusivo por LIVE/REC.", "#fbbf24");
            return;
        }

        string input = _streamVideoSourceInput.Text?.Trim() ?? "";
        StartFfmpegExternalPreview(kind, input);
        UpdateStreamingPreview();
    }

    private async Task<LinuxStreamCaptureProvider> StartWaylandPortalCaptureAsync(
        NLStreamVideoSource kind,
        int fps,
        bool forceRepick)
    {
        if (!forceRepick &&
            _externalStreamCapture is { IsRunning: true, IsWaylandPortal: true } active &&
            active.SourceKind == kind)
        {
            return active;
        }

        if (_externalCaptureStarting)
            throw new InvalidOperationException("Ya hay un diálogo del portal Wayland abierto. Completa o cancela la selección actual.");

        _externalCaptureStarting = true;
        _externalCaptureLastError = null;
        UpdateExternalPreviewActionButtons();
        UpdateStreamingPreview();

        CancellationTokenSource cts = new();
        Interlocked.Exchange(ref _portalStartCts, cts)?.Dispose();

        try
        {
            SetMessage(kind == NLStreamVideoSource.Window
                ? "Portal Wayland: selecciona la ventana en el diálogo del sistema…"
                : "Portal Wayland: selecciona el monitor o pantalla en el diálogo del sistema…");

            LinuxStreamCaptureProvider nextCapture = await LinuxStreamCaptureProvider.StartWaylandPortalAsync(kind, fps, cts.Token);
            DisposeExternalStreamCapture(cancelPendingPortal: false);
            AttachExternalCapture(nextCapture);
            _activeStreamSourceKindInt = (int)kind;

            await nextCapture.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5), cts.Token);
            SetMessage($"Portal Wayland activo ({nextCapture.Width}×{nextCapture.Height} · PipeWire).");
            return nextCapture;
        }
        finally
        {
            _externalCaptureStarting = false;
            if (ReferenceEquals(_portalStartCts, cts))
                _portalStartCts = null;
            cts.Dispose();
            UpdateExternalPreviewActionButtons();
            UpdateStreamingPreview();
        }
    }

    private async Task EnsureWaylandPortalCaptureReadyAsync(NLStreamSettings settings)
    {
        if (!RequiresWaylandPortalCapture(settings))
            return;

        LinuxStreamCaptureProvider capture = await StartWaylandPortalCaptureAsync(
            settings.VideoSource,
            Math.Clamp(settings.Fps, 1, 60),
            forceRepick: false);

        if (!capture.HasFrame)
        {
            bool gotFrame = await capture.WaitForFirstFrameAsync(TimeSpan.FromSeconds(5));
            if (!gotFrame)
                throw new InvalidOperationException("El portal Wayland abrió PipeWire pero aún no llegaron frames de video.");
        }
    }

    private void StopExternalPreviewByUser()
    {
        if (_streaming.IsLive || _streaming.IsRecording)
        {
            SetMessage("Detén LIVE y REC antes de cerrar la captura activa.", "#fbbf24");
            return;
        }
        DisposeExternalStreamCapture();
        DisposeStreamPreviewBitmap();
        UpdateExternalPreviewActionButtons();
        UpdateStreamingPreview();
    }

    private void CleanupExternalCaptureIfUnused()
    {
        if (_streaming.IsLive || _streaming.IsRecording)
            return;

        NLStreamVideoSource kind = SelectedVideoSource();
        bool previewStillNeedsIt = _isStreamingPageVisible &&
            kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera &&
            _externalStreamCapture is { IsRunning: true } active &&
            active.SourceKind == kind;

        if (!previewStillNeedsIt)
            DisposeExternalStreamCapture();

        NLStreamVideoSource secondKind = SelectedSecondaryVideoSource();
        bool secondaryStillNeedsIt = _isStreamingPageVisible && IsDualScreenEnabled() &&
            secondKind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera &&
            _secondaryStreamCapture is { IsRunning: true } activeSecond &&
            activeSecond.SourceKind == secondKind;

        if (!secondaryStillNeedsIt)
            DisposeSecondaryStreamCapture();
    }

    private void OnStreamingActivityChanged()
    {
        if (!_streaming.IsLive && !_streaming.IsRecording)
        {
            _activeStreamSourceKindInt = (int)SelectedVideoSource();
            _activeSecondarySourceKindInt = (int)SelectedSecondaryVideoSource();
            CleanupExternalCaptureIfUnused();
            if (_isStreamingPageVisible && SelectedVideoSource() == NLStreamVideoSource.Camera && _externalStreamCapture is null)
                StartAutoExternalPreviewIfEligible();
        }
        UpdateExternalPreviewActionButtons();
        UpdateSecondaryPreviewActionButtons();
    }

    private void DisposeExternalStreamCapture(bool cancelPendingPortal = true)
    {
        if (cancelPendingPortal)
        {
            CancellationTokenSource? pending = Interlocked.Exchange(ref _portalStartCts, null);
            if (pending is not null)
            {
                try { pending.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        LinuxStreamCaptureProvider? capture = Interlocked.Exchange(ref _externalStreamCapture, null);
        if (capture is not null)
        {
            try { capture.Dispose(); } catch { }
        }
    }

    private void HostOnVisionSettingsChanged() =>
        Dispatcher.UIThread.Post(() =>
        {
            SyncVisionUi();
            UpdateIntegrationMicrophoneUi();
            UpdateStreamingPreview();
        });

    private void OnStreamingPageVisibilityChanged(bool visible)
    {
        _isStreamingPageVisible = visible;
        if (visible)
        {
            StartAutoExternalPreviewIfEligible();
            UpdateExternalPreviewActionButtons();
            UpdateStreamingPreview();
            if (!_streamPreviewTimer.IsEnabled)
                _streamPreviewTimer.Start();
            return;
        }
        _streamPreviewTimer.Stop();
        CleanupExternalCaptureIfUnused();
    }

    private void UpdateStreamingPreview()
    {
        LinuxVisionRuntime? runtime = _host.VisionRuntime;
        LinuxVisionSettings ve = runtime?.Settings ?? _host.VisionSettings;
        LinuxVisionTelemetry? telemetry = _host.VisionTelemetry;

        NLStreamVideoSource selectedSource = SelectedVideoSource();
        bool dualMode = IsDualScreenEnabled();
        string sourceSummary = dualMode
            ? $"Doble pantalla ({CurrentVideoSourceSummary()} + {CurrentSecondaryVideoSourceSummary()})"
            : CurrentVideoSourceSummary();
        bool useVePreview = !dualMode && selectedSource == NLStreamVideoSource.VisionEngine;
        bool useExternalPreview = !dualMode && selectedSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera;
        int frameW = 0;
        int frameH = 0;
        bool hasVideo = false;
        if (dualMode)
        {
            hasVideo = PollDualScreenPreviewFrame(out frameW, out frameH);
        }
        else if (useVePreview)
        {
            hasVideo = PollVisionPreviewFrame(runtime, out frameW, out frameH);
        }
        else if (useExternalPreview)
        {
            hasVideo = PollExternalPreviewFrame(out frameW, out frameH);
        }
        else
        {
            ResetPreviewFrameState();
        }

        bool live = _streaming.IsLive;
        NLStreamMonitorSample? liveSample = _streaming.LastSample;
        bool liveSignal = live && liveSample?.IsActive == true;
        bool rec = _host.VisionRecording || _streaming.IsRecording;
        bool veActive = _host.HasVisionSession || _host.VisionRequested || runtime?.IsStreaming == true;
        bool veWaiting = useVePreview && !hasVideo && veActive && _host.VisionState is "Waiting" or "Streaming";

        SyncPreviewMuteState(runtime);

        UpdateStreamingModeButtons();
        (int aspectW, int aspectH) = ResolvePreviewAspectRatio(hasVideo, frameW, frameH);
        ApplyPreviewViewportGeometry(aspectW, aspectH, ve);

        string aspectLabel = FormatAspectSummary(_streamAspectMode, aspectW, aspectH);
        _streamPreviewAspectButton.Content = aspectLabel;
        _streamPreviewRecButton.Content = rec ? "■ Detener" : "● Grabar";
        _streamControlRecButton.Content = rec ? "■ Detener grabación" : "● Grabar video";
        if (rec)
            StylePrimaryButton(_streamControlRecButton);
        else
            StyleFlatButton(_streamControlRecButton);
        _streamPreviewMuteButton.Content = _streamPreviewMuted ? "🔇 Silencio" : "🔊 Audio";

        string profileLabel = VisionProfiles.FirstOrDefault(p => LinuxVisionSettings.ProfileId(p) == ve.Profile) ?? ve.Profile;
        int targetFps = useVePreview ? ve.Fps : ParsePositive(_streamFps.Text, 30);
        string resSummary = hasVideo ? $"{frameW}×{frameH}" : (useVePreview ? $"≤{ve.MaxSize}p" : $"{targetFps} fps");
        string fpsSummary = hasVideo && _streamMeasuredVeFps > 0.2
            ? $"{_streamMeasuredVeFps:0.#}/{targetFps} fps"
            : $"{targetFps} fps";
        string audioSummary = !ve.AudioEnabled
            ? "Audio VE off"
            : _streamPreviewMuted
                ? "Audio 🔇"
                : ve.AudioSource == LinuxAudioSource.Microphone ? "Audio Mic" : "Audio Interno";
        string accelSummary = ve.Acceleration == "Software"
            ? "SW"
            : ve.CustomAcceleration?.Backend ?? ve.HardwareBackend;
        string decoderSummary = telemetry is not null && telemetry.DecoderBackend != "Unavailable"
            ? telemetry.DecoderBackend
            : accelSummary;
        string transportLabel = _streamModeSelector.SelectedIndex == 1 ? "OBS WebSocket" : "RTMP directo";

        ApplyPreviewBadgeAndMessages(
            selectedSource, sourceSummary,
            hasVideo, veWaiting, live, liveSignal, rec, liveSample,
            ve, profileLabel, resSummary, fpsSummary, audioSummary, decoderSummary, transportLabel, aspectLabel);

        SyncStreamingMonitorWithVision(useVePreview && hasVideo, veWaiting, live, _host.VisionRecording, frameW, frameH, ve, telemetry, profileLabel, decoderSummary);
    }

    private void ResetPreviewFrameState()
    {
        _lastPreviewFrameSource = null;
        _streamPreviewFrameSequence = 0;
        _streamPreviewVideoWidth = 0;
        _streamPreviewVideoHeight = 0;
        _streamMeasuredVeFps = 0;
        _streamFpsWindowFrames = 0;
        _streamFpsWindowStartUtc = DateTime.UtcNow;
        DisposeStreamPreviewBitmap();
        _streamPreviewCenterInfo.IsVisible = true;
    }

    private bool PollVisionPreviewFrame(LinuxVisionRuntime? runtime, out int width, out int height)
    {
        if (!ReferenceEquals(_lastPreviewFrameSource, runtime))
        {
            _lastPreviewFrameSource = runtime;
            _streamPreviewFrameSequence = 0;
            _streamMeasuredVeFps = 0;
            _streamFpsWindowFrames = 0;
            _streamFpsWindowStartUtc = DateTime.UtcNow;
        }

        if (runtime is not null && runtime.TryGetPreviewFrame(ref _streamPreviewFrameSequence, ref _streamPreviewRgba, out width, out height, out bool updated))
        {
            return PresentPreviewFrame(width, height, updated);
        }

        ResetPreviewFrameState();
        width = 0;
        height = 0;
        return false;
    }

    private bool PollDualScreenPreviewFrame(out int width, out int height)
    {
        if (!ReferenceEquals(_lastPreviewFrameSource, _dualCompositor))
        {
            _lastPreviewFrameSource = _dualCompositor;
            _streamPreviewFrameSequence = 0;
            _streamMeasuredVeFps = 0;
            _streamFpsWindowFrames = 0;
            _streamFpsWindowStartUtc = DateTime.UtcNow;
        }

        if (TryGetActiveStreamFrame(ref _streamPreviewFrameSequence, ref _streamPreviewRgba, out width, out height, out bool updated))
        {
            return PresentPreviewFrame(width, height, updated);
        }

        width = 0;
        height = 0;
        DisposeStreamPreviewBitmap();
        _streamPreviewCenterInfo.IsVisible = true;
        return false;
    }

    private bool PollExternalPreviewFrame(out int width, out int height)
    {
        LinuxStreamCaptureProvider? capture = _externalStreamCapture;
        if (capture is null || !capture.IsRunning || capture.SourceKind != SelectedVideoSource())
        {
            ResetPreviewFrameState();
            width = 0;
            height = 0;
            return false;
        }

        if (!ReferenceEquals(_lastPreviewFrameSource, capture))
        {
            _lastPreviewFrameSource = capture;
            _streamPreviewFrameSequence = 0;
            _streamMeasuredVeFps = 0;
            _streamFpsWindowFrames = 0;
            _streamFpsWindowStartUtc = DateTime.UtcNow;
        }

        if (capture.TryGetLatestRgbaFrame(ref _streamPreviewFrameSequence, ref _streamPreviewRgba, out width, out height, out bool updated))
        {
            return PresentPreviewFrame(width, height, updated);
        }

        width = 0;
        height = 0;
        DisposeStreamPreviewBitmap();
        _streamPreviewCenterInfo.IsVisible = true;
        return false;
    }

    private bool PresentPreviewFrame(int width, int height, bool updated)
    {
        _streamPreviewVideoWidth = width;
        _streamPreviewVideoHeight = height;
        if (updated)
        {
            _streamFpsWindowFrames++;
            DateTime now = DateTime.UtcNow;
            double elapsed = (now - _streamFpsWindowStartUtc).TotalSeconds;
            if (elapsed >= 1.0)
            {
                _streamMeasuredVeFps = _streamFpsWindowFrames / elapsed;
                _streamFpsWindowFrames = 0;
                _streamFpsWindowStartUtc = now;
            }
        }
        if ((updated || _streamPreviewImage.Source is null) && _streamPreviewRgba is not null)
            UpdatePreviewBitmap(_streamPreviewRgba, width, height);

        _streamPreviewImage.IsVisible = true;
        _streamPreviewCenterInfo.IsVisible = false;
        return true;
    }

    private void SyncPreviewMuteState(LinuxVisionRuntime? runtime)
    {
        if (runtime is null)
        {
            _lastMuteSyncedRuntime = null;
            return;
        }

        if (!ReferenceEquals(runtime, _lastMuteSyncedRuntime))
        {
            _lastMuteSyncedRuntime = runtime;
            if (_streamPreviewMuteDirty)
            {
                runtime.AudioMuted = _streamPreviewMuted;
                _streamPreviewMuteDirty = false;
            }
            else
            {
                _streamPreviewMuted = runtime.AudioMuted;
            }
            _lastAppliedPreviewMuted = runtime.AudioMuted;
            return;
        }

        if (_streamPreviewMuteDirty || _streamPreviewMuted != _lastAppliedPreviewMuted)
        {
            runtime.AudioMuted = _streamPreviewMuted;
            _lastAppliedPreviewMuted = _streamPreviewMuted;
            _streamPreviewMuteDirty = false;
        }
        else if (runtime.AudioMuted != _lastAppliedPreviewMuted)
        {
            _streamPreviewMuted = runtime.AudioMuted;
            _lastAppliedPreviewMuted = _streamPreviewMuted;
        }
    }

    private void DisposeStreamPreviewBitmap()
    {
        _streamPreviewImage.Source = null;
        _streamPreviewImage.IsVisible = false;
        if (_streamPreviewBitmap is not null)
        {
            _streamPreviewBitmap.Dispose();
            _streamPreviewBitmap = null;
            _streamPreviewBitmapWidth = 0;
            _streamPreviewBitmapHeight = 0;
        }
    }

    private void UpdatePreviewBitmap(byte[] rgba, int width, int height)
    {
        bool createdNew = _streamPreviewBitmap is null || _streamPreviewBitmapWidth != width || _streamPreviewBitmapHeight != height;
        WriteableBitmap targetBitmap = createdNew
            ? new WriteableBitmap(
                new PixelSize(width, height),
                new Vector(96, 96),
                PixelFormat.Rgba8888,
                AlphaFormat.Opaque)
            : _streamPreviewBitmap!;

        try
        {
            using (ILockedFramebuffer framebuffer = targetBitmap.Lock())
            {
                int srcStride = checked(width * 4);
                int dstStride = framebuffer.RowBytes;
                if (dstStride == srcStride)
                {
                    Marshal.Copy(rgba, 0, framebuffer.Address, srcStride * height);
                }
                else
                {
                    int copyBytes = Math.Min(srcStride, dstStride);
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(rgba, y * srcStride, framebuffer.Address + y * dstStride, copyBytes);
                }
            }
        }
        catch
        {
            if (createdNew)
                targetBitmap.Dispose();
            throw;
        }

        WriteableBitmap? previousBitmap = createdNew ? _streamPreviewBitmap : null;
        if (createdNew)
        {
            _streamPreviewBitmap = targetBitmap;
            _streamPreviewBitmapWidth = width;
            _streamPreviewBitmapHeight = height;
        }

        if (!ReferenceEquals(_streamPreviewImage.Source, targetBitmap))
            _streamPreviewImage.Source = targetBitmap;
        previousBitmap?.Dispose();
        _streamPreviewImage.InvalidateVisual();
    }

    private void UpdateStreamingModeButtons()
    {
        foreach (Button button in _streamModeButtons)
        {
            bool active = string.Equals(button.Tag as string, _streamViewMode, StringComparison.Ordinal);
            if (active)
                StylePrimaryButton(button);
            else
                StyleFlatButton(button);
        }
    }

    private void UpdateChatFilterButtons()
    {
        foreach (Button button in _streamChatFilterButtons)
        {
            bool active = string.Equals(button.Tag as string, _streamChatFilter, StringComparison.Ordinal);
            if (active)
                StylePrimaryButton(button);
            else
                StyleFlatButton(button);
        }
    }

    private (int Width, int Height) ResolvePreviewAspectRatio(bool hasVideo, int frameW, int frameH)
    {
        if (_streamAspectMode == "16:9") return (16, 9);
        if (_streamAspectMode == "9:16") return (9, 16);
        if (hasVideo && frameW > 0 && frameH > 0) return (frameW, frameH);
        if (_streamViewMode != "REC" && TryParseFilterScale(_streamVideoFilter.Text, out int fw, out int fh))
            return (fw, fh);
        return (16, 9);
    }

    private static bool TryParseFilterScale(string? filter, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(filter)) return false;
        Match m = Regex.Match(filter, @"scale\s*=\s*(\d{2,4})\s*[:x]\s*(\d{2,4})", RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        return int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out width) &&
               int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out height) &&
               width > 0 && height > 0;
    }

    private void ApplyPreviewViewportGeometry(int aspectW, int aspectH, LinuxVisionSettings ve)
    {
        bool portrait = aspectH > aspectW;
        double resScale = ve.MaxSize <= 480 ? 0.88 : ve.MaxSize <= 720 ? 0.94 : 1.0;

        if (portrait)
        {
            int frameHeight = (int)Math.Clamp(Math.Round(286 * resScale), 230, 296);
            int frameWidth = (int)Math.Clamp(Math.Round(frameHeight * (double)aspectW / aspectH), 130, 320);
            _streamPreviewFrameHost.HorizontalAlignment = HorizontalAlignment.Center;
            _streamPreviewFrameHost.Width = frameWidth;
            _streamPreviewFrameHost.Height = frameHeight;
            _streamPreviewViewport.MinHeight = frameHeight + 76;
        }
        else
        {
            int frameHeight = (int)Math.Clamp(Math.Round(410.0 * aspectH / aspectW * resScale), 185, 245);
            _streamPreviewFrameHost.HorizontalAlignment = HorizontalAlignment.Stretch;
            _streamPreviewFrameHost.Width = double.NaN;
            _streamPreviewFrameHost.Height = frameHeight;
            _streamPreviewViewport.MinHeight = frameHeight + 76;
        }
    }

    private static string FormatAspectSummary(string mode, int width, int height)
    {
        if (mode != "AUTO") return mode;
        int gcd = Gcd(Math.Max(1, width), Math.Max(1, height));
        int rw = Math.Max(1, width) / gcd;
        int rh = Math.Max(1, height) / gcd;
        if (rw > 32 || rh > 32)
            return height > width ? "AUTO · V" : "AUTO · H";
        return $"AUTO · {rw}:{rh}";
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    private void ApplyPreviewBadgeAndMessages(
        NLStreamVideoSource selectedSource,
        string sourceSummary,
        bool hasVideo,
        bool veWaiting,
        bool live,
        bool liveSignal,
        bool rec,
        NLStreamMonitorSample? liveSample,
        LinuxVisionSettings ve,
        string profileLabel,
        string resSummary,
        string fpsSummary,
        string audioSummary,
        string decoderSummary,
        string transportLabel,
        string aspectLabel)
    {
        bool isVe = selectedSource == NLStreamVideoSource.VisionEngine;
        bool isWaylandPortal = !isVe && IsWaylandPortalSelected();
        if (hasVideo && live && rec)
        {
            _streamPreviewBadge.Text = "● EN VIVO + GRABANDO";
            _streamPreviewBadge.Foreground = Brush("GreenBrush");
        }
        else if (hasVideo && rec)
        {
            _streamPreviewBadge.Text = "● GRABANDO VIDEO";
            _streamPreviewBadge.Foreground = Brush("OrangeBrush");
        }
        else if (hasVideo && live)
        {
            _streamPreviewBadge.Text = "● EN VIVO";
            _streamPreviewBadge.Foreground = Brush("GreenBrush");
        }
        else if (hasVideo)
        {
            _streamPreviewBadge.Text = "● VISTA PREVIA ACTIVA";
            _streamPreviewBadge.Foreground = Brush("AccentTextBrush");
        }
        else if (!isVe && _externalCaptureStarting)
        {
            _streamPreviewBadge.Text = "⌛ ELIGIENDO PANTALLA…";
            _streamPreviewBadge.Foreground = Brush("AccentTextBrush");
        }
        else if (live && rec)
        {
            _streamPreviewBadge.Text = "● EN VIVO + GRABANDO";
            _streamPreviewBadge.Foreground = Brush("GreenBrush");
        }
        else if (liveSignal)
        {
            _streamPreviewBadge.Text = isVe ? "● EN VIVO (SIN SEÑAL DE TELÉFONO)" : "● EN VIVO";
            _streamPreviewBadge.Foreground = Brush(isVe ? "DangerForegroundBrush" : "GreenBrush");
        }
        else if (live)
        {
            _streamPreviewBadge.Text = "⌛ CONECTANDO…";
            _streamPreviewBadge.Foreground = Brush("OrangeBrush");
        }
        else if (rec)
        {
            _streamPreviewBadge.Text = "● GRABANDO VIDEO";
            _streamPreviewBadge.Foreground = Brush("OrangeBrush");
        }
        else if (veWaiting)
        {
            _streamPreviewBadge.Text = "⌛ ESPERANDO TELÉFONO…";
            _streamPreviewBadge.Foreground = Brush("AccentTextBrush");
        }
        else if (!isVe)
        {
            _streamPreviewBadge.Text = "LISTO · " + sourceSummary.ToUpperInvariant();
            _streamPreviewBadge.Foreground = Brush("AccentTextBrush");
        }
        else
        {
            _streamPreviewBadge.Text = "LISTO · SIN SEÑAL";
            _streamPreviewBadge.Foreground = Brush("MutedBrush");
        }

        if (!hasVideo)
        {
            if (!isVe)
            {
                if (_externalCaptureStarting)
                {
                    _streamPreviewTitle.Text = "Elige una pantalla o ventana…";
                    _streamPreviewSub.Text = "Selecciona lo que quieres compartir en la ventana del sistema.";
                }
                else if (live)
                {
                    _streamPreviewTitle.Text = $"Transmitiendo en vivo · {sourceSummary}";
                    _streamPreviewSub.Text = $"{liveSample?.FpsLabel ?? "—"} fps · {liveSample?.BitrateLabel ?? "—"}";
                }
                else if (rec)
                {
                    _streamPreviewTitle.Text = $"Grabando video · {sourceSummary}";
                    _streamPreviewSub.Text = $"Guardando en {(!string.IsNullOrWhiteSpace(_streamRecordingDirectory.Text) ? _streamRecordingDirectory.Text.Trim() : _host.VisionSettings.RecordingDirectory)}";
                }
                else if (!string.IsNullOrWhiteSpace(_externalCaptureLastError))
                {
                    _streamPreviewTitle.Text = "Vista previa detenida";
                    _streamPreviewSub.Text = _externalCaptureLastError!;
                }
                else if (isWaylandPortal)
                {
                    _streamPreviewTitle.Text = $"Listo · {sourceSummary}";
                    _streamPreviewSub.Text = "Pulsa 'Elegir pantalla / Vista previa' o inicia directamente en vivo o grabación.";
                }
                else
                {
                    _streamPreviewTitle.Text = $"Fuente lista · {sourceSummary}";
                    _streamPreviewSub.Text = "Pulsa ▶ Ver vista previa, ▶ Iniciar en vivo o ● Grabar video.";
                }
            }
            else if (live)
            {
                _streamPreviewTitle.Text = $"En vivo ({liveSample?.StateLabel ?? "Conectando"})";
                _streamPreviewSub.Text = "Abre VER PANTALLA en VisionEngine para mostrar el teléfono aquí.";
            }
            else if (veWaiting)
            {
                _streamPreviewTitle.Text = "Esperando pantalla del teléfono…";
                _streamPreviewSub.Text = $"≤{ve.MaxSize}p · {ve.Fps} fps · {ve.Bitrate}";
            }
            else if (_streamViewMode == "REC")
            {
                _streamPreviewTitle.Text = "Listo para grabar video";
                _streamPreviewSub.Text = $"Abre VER PANTALLA en VisionEngine o cambia a Pantalla / Cámara.";
            }
            else
            {
                _streamPreviewTitle.Text = "Sin señal de video";
                _streamPreviewSub.Text = "Abre VER PANTALLA en VisionEngine o selecciona tu pantalla o cámara.";
            }
        }

        _streamPreviewMeta.Text = isVe
            ? $"{sourceSummary} · {aspectLabel} · {resSummary} · {fpsSummary} · {audioSummary}"
            : $"{sourceSummary} · {aspectLabel} · {(hasVideo ? resSummary + " · " : "")}{fpsSummary} · {_streamBitrate.Text?.Trim()} kbps";
    }

    private void SyncStreamingMonitorWithVision(
        bool hasVideo,
        bool veWaiting,
        bool live,
        bool rec,
        int frameW,
        int frameH,
        LinuxVisionSettings ve,
        LinuxVisionTelemetry? telemetry,
        string profileLabel,
        string decoderSummary)
    {
        if (live)
        {
            _streamMonitorShowingVe = false;
            return;
        }

        if (hasVideo || rec || veWaiting)
        {
            _streamMonitorShowingVe = true;
            _streamMonitorState.Text = rec
                ? "Teléfono · Grabando video"
                : hasVideo
                    ? "Teléfono · Video activo"
                    : "Teléfono · Esperando señal";
            _streamMonitorState.Foreground = Brush(rec ? "OrangeBrush" : hasVideo ? "GreenBrush" : "AccentTextBrush");
            _streamMonitorFps.Text = hasVideo && _streamMeasuredVeFps > 0.2
                ? $"{_streamMeasuredVeFps:0.#} / {ve.Fps} fps"
                : $"{ve.Fps} fps";
            _streamMonitorBitrate.Text = ve.Bitrate;
            _streamMonitorDuration.Text = hasVideo ? $"{frameW}×{frameH}" : $"≤{ve.MaxSize}p";
            _streamMonitorHealthLabel.Text = "AUDIO";
            _streamMonitorHealth.Text = ve.AudioEnabled ? (_streamPreviewMuted ? "Silenciado" : "Activo") : "Apagado";
            _streamMonitorDetail.Text = rec
                ? (telemetry?.RecordingStatus is { Length: > 0 } recStatus ? recStatus : "Grabando video…")
                : hasVideo
                    ? $"Video del teléfono activo ({frameW}×{frameH})."
                    : $"Esperando video del teléfono (≤{ve.MaxSize}p · {ve.Fps} fps).";
            return;
        }

        if (_streamMonitorShowingVe)
        {
            _streamMonitorShowingVe = false;
            NLStreamMode mode = _streamModeSelector.SelectedIndex == 1 ? NLStreamMode.ObsWebSocket : NLStreamMode.Rtmp;
            UpdateStreamingMonitor(_streaming.LastSample ?? IdleStreamSample(mode));
        }
    }

    private void SendStreamChatMessage()
    {
        string text = (_streamChatInput.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return;
        _streamChatItems.Add(("HOST", "#0E7490", "NOVORA", DateTime.Now.ToString("HH:mm"), text));
        _streamChatInput.Text = string.Empty;
        RenderStreamChat();
    }

    private void RenderStreamChat()
    {
        _streamChatList.Children.Clear();
        var filtered = _streamChatFilter == "Todos"
            ? _streamChatItems
            : _streamChatItems.Where(m => m.Plat == _streamChatFilter).ToList();
        _streamChatCount.Text = $"{filtered.Count} msgs";
        if (filtered.Count == 0)
        {
            _streamChatList.Children.Add(Caption("Sin comentarios todavía. Los mensajes del live aparecerán aquí."));
            return;
        }
        foreach (var item in filtered)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new Border
            {
                Background = Brush(item.Color),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                Child = new TextBlock { Text = item.Plat, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
            });
            row.Children.Add(new TextBlock { Text = $"{item.Time} {item.User}:", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brush("TextBrush") });
            row.Children.Add(new TextBlock { Text = item.Text, FontSize = 12, Foreground = Brush("TextBrush"), TextWrapping = TextWrapping.Wrap });
            _streamChatList.Children.Add(row);
        }
        _streamChatScroll.ScrollToEnd();
    }

    private static TextBox StreamField(string watermark, string text, bool password = false) => new()
    {
        Watermark = watermark,
        Text = text,
        PasswordChar = password ? '•' : '\0',
        Foreground = Brush("InputForegroundBrush"),
        Background = Brush("InputBackgroundBrush"),
        BorderBrush = Brush("InputBorderBrush"),
        MinHeight = 38
    };

    private static TextBlock MonitorValue(string text) => new()
    {
        Text = text,
        FontSize = 15,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush("TextBrush"),
        Margin = new Thickness(0, 2, 8, 4)
    };

    private static StackPanel StreamMetric(string label, TextBlock value) =>
        StreamMetric(Label(label, "MutedBrush", 11, true), value);

    private static StackPanel StreamMetric(TextBlock label, TextBlock value) => new()
    {
        Spacing = 2,
        Margin = new Thickness(0, 0, 8, 4),
        Children = { label, value }
    };

    private static Grid TwoColumns(AvaloniaControl left, AvaloniaControl right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        grid.Children.Add(left);
        grid.Children.Add(right);
        Grid.SetColumn(right, 2);
        return grid;
    }

    private void UpdateStreamingPanels()
    {
        bool obs = _streamModeSelector.SelectedIndex == 1;
        _streamRtmpPanel.IsVisible = !obs;
        _streamObsPanel.IsVisible = obs;
        _streamAdvanced.IsVisible = !obs;
    }

    private void UpdateStreamingState()
    {
        bool rec = _host.VisionRecording || _streaming.IsRecording;
        _streamState.Text = (_streaming.IsLive, rec) switch
        {
            (true, true) => "En vivo + Grabando",
            (true, false) => "En vivo",
            (false, true) => "Grabando video",
            _ => "Detenido"
        };
        _streamState.Foreground = Brush(_streaming.IsLive ? "GreenBrush" : rec ? "OrangeBrush" : "MutedBrush");
        _streamStartButton.IsEnabled = !_streamTransitionBusy && !_streaming.IsLive;
        _streamStopButton.IsEnabled = !_streamTransitionBusy && _streaming.IsLive;
        _streamControlRecButton.IsEnabled = !_streamRecBusy;
        UpdateStreamingPreview();
    }

    private void UpdateStreamingMonitor(NLStreamMonitorSample sample)
    {
        _streamMonitorState.Text = $"{sample.StateLabel}";
        _streamMonitorState.Foreground = Brush(sample.State switch
        {
            NLStreamMonitorState.Active => "GreenBrush",
            NLStreamMonitorState.Reconnecting or NLStreamMonitorState.NoSignal => "OrangeBrush",
            NLStreamMonitorState.Error => "DangerForegroundBrush",
            _ => "MutedBrush"
        });
        _streamMonitorFps.Text = sample.FpsLabel;
        _streamMonitorBitrate.Text = sample.BitrateLabel;
        _streamMonitorDuration.Text = sample.DurationLabel;
        _streamMonitorHealthLabel.Text = sample.Mode == NLStreamMode.Rtmp ? "RENDIMIENTO" : "CONGESTIÓN";
        _streamMonitorHealth.Text = sample.HealthLabel;
        _streamMonitorDetail.Text = sample.Detail;
    }

    private static NLStreamMonitorSample IdleStreamSample(NLStreamMode mode) => new(
        DateTimeOffset.UtcNow, mode, NLStreamMonitorState.Idle,
        null, null, null, null, null, null,
        "Inicia un en vivo o grabación para ver el estado en tiempo real.");

    private NLStreamSettings ReadStreamingSettings() => new()
    {
        Mode = _streamModeSelector.SelectedIndex == 1 ? NLStreamMode.ObsWebSocket : NLStreamMode.Rtmp,
        VideoSource = SelectedVideoSource(),
        VideoSourceInput = _streamVideoSourceInput.Text?.Trim() ?? "",
        VideoSourceLabel = CurrentVideoSourceSummary(),
        DualScreenEnabled = IsDualScreenEnabled(),
        SecondaryVideoSource = SelectedSecondaryVideoSource(),
        SecondaryVideoSourceInput = CurrentSecondaryVideoSourceInput(),
        SecondaryVideoSourceLabel = CurrentSecondaryVideoSourceSummary(),
        DualScreenLayout = SelectedDualLayout(),
        DualScreenPipScalePercent = SelectedDualPipScalePercent(),
        RtmpUrl = _streamRtmpUrl.Text?.Trim() ?? "",
        RtmpKey = _streamRtmpKey.Text?.Trim() ?? "",
        BitrateKbps = ParsePositive(_streamBitrate.Text, 4500),
        Fps = ParsePositive(_streamFps.Text, 30),
        ObsHost = _streamObsHost.Text?.Trim() is { Length: > 0 } host ? host : "127.0.0.1",
        ObsPort = ParsePositive(_streamObsPort.Text, 4455),
        ObsPassword = _streamObsPassword.Text ?? "",
        ObsScene = _streamObsScene.Text?.Trim() ?? "",
        Encoder = (_streamEncoder.SelectedItem as string) switch
        {
            "Procesador (CPU)" or "libx264 (CPU)" => "libx264",
            "NVIDIA (NVENC)" or "NVENC (NVIDIA)" => "h264_nvenc",
            "Intel (QSV)" or "QSV (Intel)" => "h264_qsv",
            "AMD (AMF)" or "AMF (AMD)" => "h264_amf",
            _ => "auto"
        },
        Preset = _streamPreset.SelectedItem as string ?? "veryfast",
        Tune = _streamTune.SelectedItem as string ?? "zerolatency",
        KeyframeSeconds = ParsePositive(_streamKeyframe.Text, 2),
        AudioEnabled = _streamAudioEnabled.IsChecked == true,
        AudioBitrateKbps = ParsePositive(_streamAudioBitrate.Text, 160),
        AudioDevice = _streamAudioDevice.Text?.Trim() ?? "",
        MicrophoneEnabled = _streamMicEnabled.IsChecked == true,
        MicrophoneDevice = _streamMicDevice.Text?.Trim() ?? "",
        VideoFilter = _streamVideoFilter.Text?.Trim() ?? "",
        PixelFormat = _streamPixelFormat.SelectedItem as string ?? "yuv420p",
        LowLatency = _streamLowLatency.IsChecked == true,
        RecordingDirectory = _streamRecordingDirectory.Text?.Trim() ?? ""
    };

    private static int ParsePositive(string? text, int fallback) =>
        int.TryParse(text, out int value) && value > 0 ? value : fallback;

    private async Task StartStreamingAsync()
    {
        if (_streamTransitionBusy)
            return;
        _streamTransitionBusy = true;
        UpdateStreamingState();
        try
        {
            NLStreamSettings settings = ReadStreamingSettings();
            TryAutoSaveStreamingSettings(settings);
            _activeStreamSourceKindInt = (int)settings.VideoSource;
            _activeSecondarySourceKindInt = (int)settings.SecondaryVideoSource;
            _activeDualScreenEnabled = settings.DualScreenEnabled;
            _activeDualLayout = settings.DualScreenLayout;
            _activeDualPipScale = settings.DualScreenPipScalePercent;

            if (settings.Mode == NLStreamMode.Rtmp)
            {
                if (settings.DualScreenEnabled)
                {
                    await EnsureDualScreenCapturesReadyAsync(settings);
                }
                else if (RequiresWaylandPortalCapture(settings))
                {
                    await EnsureWaylandPortalCaptureReadyAsync(settings);
                }
                else if (settings.VideoSource == NLStreamVideoSource.Camera)
                {
                    // V4L2 es exclusivo en Linux: liberar vista previa antes de que ffmpeg abra /dev/video*.
                    DisposeExternalStreamCapture();
                }
            }

            await _streaming.StartAsync(settings);
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: " + ex.Message, "#fbbf24");
            OnStreamingActivityChanged();
        }
        finally
        {
            _streamTransitionBusy = false;
            UpdateExternalPreviewActionButtons();
            UpdateStreamingState();
        }
    }

    private async Task StopStreamingAsync()
    {
        if (_streamTransitionBusy)
            return;
        _streamTransitionBusy = true;
        UpdateStreamingState();
        try
        {
            await _streaming.StopAsync(ReadStreamingSettings());
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: " + ex.Message, "#fbbf24");
        }
        finally
        {
            OnStreamingActivityChanged();
            if (_externalStreamCapture is null)
                DisposeStreamPreviewBitmap();
            _streamTransitionBusy = false;
            UpdateExternalPreviewActionButtons();
            UpdateStreamingState();
        }
    }

    private async Task ToggleStreamingRecordingAsync()
    {
        if (_streamRecBusy)
            return;
        _streamRecBusy = true;
        _streamPreviewRecButton.IsEnabled = false;
        _streamControlRecButton.IsEnabled = false;
        try
        {
            if (_streaming.IsRecording)
            {
                await _streaming.StopRecordingAsync();
                OnStreamingActivityChanged();
                SetMessage("REC: grabación detenida.");
            }
            else if (_host.VisionRecording && _host.VisionRuntime is { } runtime)
            {
                await runtime.StopRecordingAsync();
            }
            else if (!IsDualScreenEnabled() && SelectedVideoSource() == NLStreamVideoSource.VisionEngine)
            {
                _activeStreamSourceKindInt = (int)NLStreamVideoSource.VisionEngine;
                TryAutoSaveStreamingSettings(ReadStreamingSettings());
                _host.StartVisionRecording();
            }
            else
            {
                NLStreamSettings recSettings = ReadStreamingSettings();
                TryAutoSaveStreamingSettings(recSettings);
                _activeStreamSourceKindInt = (int)recSettings.VideoSource;
                _activeSecondarySourceKindInt = (int)recSettings.SecondaryVideoSource;
                _activeDualScreenEnabled = recSettings.DualScreenEnabled;
                _activeDualLayout = recSettings.DualScreenLayout;
                _activeDualPipScale = recSettings.DualScreenPipScalePercent;

                if (recSettings.DualScreenEnabled)
                {
                    await EnsureDualScreenCapturesReadyAsync(recSettings);
                }
                else if (RequiresWaylandPortalCapture(recSettings))
                {
                    await EnsureWaylandPortalCaptureReadyAsync(recSettings);
                }
                else if (recSettings.VideoSource == NLStreamVideoSource.Camera)
                {
                    DisposeExternalStreamCapture();
                }

                string recDir = !string.IsNullOrWhiteSpace(recSettings.RecordingDirectory)
                    ? recSettings.RecordingDirectory
                    : _host.VisionSettings.RecordingDirectory;
                string path = await _streaming.StartRecordingAsync(recSettings, recDir);
                SetMessage("REC: grabando en " + Path.GetFileName(path));
            }
        }
        catch (Exception ex)
        {
            SetMessage(ex.Message, "DangerForegroundBrush");
            OnStreamingActivityChanged();
        }
        finally
        {
            _streamRecBusy = false;
            _streamPreviewRecButton.IsEnabled = true;
            _streamControlRecButton.IsEnabled = true;
            UpdateExternalPreviewActionButtons();
            UpdateStreamingState();
        }
    }

    private async Task RefreshStreamMonitorAsync()
    {
        if (_streamMonitorRefreshBusy)
            return;
        _streamMonitorRefreshBusy = true;
        try
        {
            await _streaming.RefreshMonitorAsync();
        }
        catch (Exception ex)
        {
            SetMessage("Monitor de streaming: " + ex.Message, "#fbbf24");
        }
        finally
        {
            _streamMonitorRefreshBusy = false;
        }
    }
}
