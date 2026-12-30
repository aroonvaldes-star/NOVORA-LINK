using NOVORA.Localization;
using NOVORA.Model;
using NOVORA.Service;
using NOVORA.ViewModel;
using NOVORA.ExInEngine;
using NOVORA.LinkEngine.Metrics;
using NOVORA.VisionEngine.Metrics;
using NOVORA.VisionEngine.Integration;
using NOVORA.NVIDIA;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ComboBox = System.Windows.Controls.ComboBox;

namespace NOVORA;

public enum NLUIMessageKind14
{
    Info,
    Success,
    Warning,
    Error
}

public partial class NLUIWindowMain : Window
{
    private readonly NLServiceNovoraPaths _paths = new();
    private readonly NLServiceSettings _settingsService = new();
    private readonly NLServiceMonitor _monitorService = new();
    private readonly NLServiceOutputProfile _outputProfileService = new();
    private readonly NLServiceUpdate _updateService = new();
    private readonly NLViewModelMain _viewModel = new();
    private readonly NLServiceADB _adb;
    private readonly NLServiceDeviceIdentity _deviceIdentity;
    private readonly NLServiceDeviceMetrics _metricsService;

    private bool _closing;
    private bool _closeCleanupCompleted14;
    private bool _shellInitialized14;
    private bool _informationalPollingSuspended14;
    private string _selectedPage14 = "Home";
    private string? _pendingTheme14;
    private CancellationTokenSource? _refreshCts14;
    private bool _exInUiApplyingVE;
    private bool _exInSlidersApplyingVE;
    private bool _exInPaddleMappingsApplyingVE;
    private ExInLiveSnapshot? _pendingExInLiveSnapshotVE;
    private int _exInLiveUpdateQueuedVE;

    private sealed record ExInPaddleTargetOption(ExInButtons Button, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly ExInPaddleTargetOption[] ExInPaddleTargetsVE =
    [
        new(ExInButtons.None, "Sin asignar"),
        new(ExInButtons.South, "A / Sur"),
        new(ExInButtons.East, "B / Este"),
        new(ExInButtons.West, "X / Oeste"),
        new(ExInButtons.North, "Y / Norte"),
        new(ExInButtons.LeftShoulder, "LB"),
        new(ExInButtons.RightShoulder, "RB"),
        new(ExInButtons.LeftStick, "Clic stick izquierdo"),
        new(ExInButtons.RightStick, "Clic stick derecho"),
        new(ExInButtons.DPadUp, "Cruceta arriba"),
        new(ExInButtons.DPadDown, "Cruceta abajo"),
        new(ExInButtons.DPadLeft, "Cruceta izquierda"),
        new(ExInButtons.DPadRight, "Cruceta derecha"),
        new(ExInButtons.Back, "Vista / Atrás"),
        new(ExInButtons.Start, "Menú / Inicio"),
        new(ExInButtons.Guide, "Guía"),
        new(ExInButtons.Touchpad, "Touchpad")
    ];

    public NLUIWindowMain()
    {
        _adb = new NLServiceADB(_paths);
        _deviceIdentity = new NLServiceDeviceIdentity(_adb, _settingsService);
        _metricsService = new NLServiceDeviceMetrics(_adb);

        InitializeComponent();
        InitializeStreaming14();
        InitializeExInPaddleMappingControlsVE();


        DataContext = _viewModel;

        NLServiceTheme.Apply(_viewModel.Theme);

        InitializeLinkEngineRuntimeLE();
        InitializeVisionEngineRuntimeVE();
        InitializeAndroidControl();
    }

    private void InitializeExInPaddleMappingControlsVE()
    {
        foreach (ComboBox comboBox in ExInPaddleMappingControlsVE())
            comboBox.ItemsSource = ExInPaddleTargetsVE;
    }

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            _ = CheckOfficialReleaseOnce14Async();

            LoadSettingsToViewModel14();
            InitializeLanguage14();
            InitializeDynamicMode14();
            // SelectionChanged fires while bindings are restored. Do not persist
            // partially loaded defaults over the user's saved configuration.
            _shellInitialized14 = true;
            ApplyTheme14(_viewModel.Theme);
            ApplyLanguage14();
            UpdateRuntimeButtons();
            ShowPage14(_selectedPage14);

            _viewModel.PropertyChanged +=
                ShellViewModel_PropertyChanged14;

            Closed += ShellWindow_Closed14;
            NLLocalization.LanguageChanged += OnLanguageChanged14;
            Closed += (_, _) => NLLocalization.LanguageChanged -= OnLanguageChanged14;

            await RefreshDevicesAsync(
                force: true);
            // ExIn can take several seconds to reach the phone; discovery and
            // LAN trust must not wait for it.
            Task exInStart = EnsureExInStandaloneAsync();

            await StartDiscoveryLifecycleNVAsync();
            await RestoreAndroidTrustAsync();
            await exInStart;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Window_Loaded error: {ex}");
            ShowTopMessage14(
                "No se pudo inicializar la UI. Revisa el diagnóstico del motor y el dispositivo.",
                NLUIMessageKind14.Error);
        }
    }

    private async void Window_Closing(
        object? sender,
        CancelEventArgs e)
    {
        if (_closeCleanupCompleted14)
        {
            return;
        }

        e.Cancel = true;

        if (_closing)
        {
            return;
        }

        _closing = true;
        _androidVisionTelemetry.SetRequested(false);
        StopAndroidLanNetworkWatch();
        _officialReleaseCts14.Cancel();
        CloseAndroidDownload();
        _refreshCts14?.Cancel();

        _viewModel.PropertyChanged -=
            ShellViewModel_PropertyChanged14;

        try
        {
            await CleanupBeforeClose14Async();
        }
        finally
        {
            _closeCleanupCompleted14 = true;

            if (Dispatcher.CheckAccess())
            {
                Close();
            }
            else
            {
                _ = Dispatcher.InvokeAsync(
                    Close);
            }
        }
    }

    private async Task CleanupBeforeClose14Async()
    {
        await RunCloseStep14Async(
            StopDiscoveryLifecycleNVAsync);

        await RunCloseStep14Async(
            () => StopAndroidControlAsync(
                preserveTrustListening: true));

        await RunCloseStep14Async(
            () =>
            {
                _androidTrustStore?.Dispose();
                _androidUsbTrustStore?.Dispose();
                return Task.CompletedTask;
            });

        _androidTrustStore = null;
        _androidUsbTrustStore = null;
        _viewModel.PropertyChanged -= AndroidControlPropertyChanged;

        await RunCloseStep14Async(
            ShutdownLinkEngineRuntimeLEAsync);

        await RunCloseStep14Async(
            ShutdownVisionEngineRuntimeVEAsync);

        await RunCloseStep14Async(
            () => _streaming14.DisposeAsync().AsTask());

        if (_exInControlSession is { } controlSession14)
        {
            await RunCloseStep14Async(
                async () =>
                    await controlSession14.DisposeAsync());

            _exInControlSession = null;
        }

        if (_exInEngine is { } exInEngine14)
        {
            exInEngine14.Manager.StatusChangedVE -= ShellGamepad_StatusChangedVE;
            exInEngine14.Manager.LiveSnapshotChangedVE -= ShellGamepad_LiveSnapshotChangedVE;
            exInEngine14.Manager.BatteryAlertVE -= ShellGamepad_BatteryAlertVE;

            await RunCloseStep14Async(
                async () =>
                {
                    await _exInInitialization;
                    await exInEngine14.DisposeAsync();
                });

            _exInEngine = null;
        }
    }

    private static async Task RunCloseStep14Async(
        Func<Task> closeStep14)
    {
        try
        {
            await closeStep14().WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(
                $"NOVORA close cleanup error: {ex}");
        }
    }

    private void ShellWindow_Closed14(
        object? sender,
        EventArgs e)
    {
        Closed -= ShellWindow_Closed14;
        _officialReleaseCts14.Dispose();
        System.Windows.Application.Current.Shutdown();
    }

    private void ShellRoot_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        ShowPage14(_selectedPage14);
        AnimateShellIn14(ShellRoot14);
    }

    private void TitleBar_MouseLeftButtonDown(
        object sender,
        MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState =
                WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;

            return;
        }

        try
        {
            DragMove();
        }
        catch
        {
        }
    }

    private void Minimize_Click(
        object sender,
        RoutedEventArgs e)
    {
        ShowInTaskbar =
            false;

        Hide();
    }

    private void MaximizeRestore_Click(
        object sender,
        RoutedEventArgs e)
    {
        WindowState =
            WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
    }

    private void Window_StateChanged(
        object? sender,
        EventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }
        ApplyVisionTelemetryRequest14();

        // Icono vectorial: doble cuadro para restaurar cuando está maximizada, cuadro para maximizar.
        MaximizeRestoreIcon14.Data = System.Windows.Media.Geometry.Parse(
            WindowState == WindowState.Maximized
                ? "M2.5,0.5 H9.5 V7.5 M0.5,2.5 H7.5 V9.5 H0.5 Z"
                : "M0.5,0.5 H9.5 V9.5 H0.5 Z");

        AutomationProperties.SetName(
            MaximizeRestoreButton14,
            WindowState == WindowState.Maximized
                ? "Restaurar NOVORA"
                : "Maximizar NOVORA");

        MaximizeRestoreButton14.ToolTip =
            WindowState == WindowState.Maximized
                ? "Restaurar"
                : "Maximizar";
    }

    private void Close_Click(
        object sender,
        RoutedEventArgs e)
        => Close();

    private async void RefreshDevices_Click(
        object sender,
        RoutedEventArgs e)
        => await RefreshDevicesAsync(
            force: true);

    private async void MainActionButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        try
        {
            await ToggleVisionEngineVEAsync();
        }
        catch (Exception ex)
        {
            ShowTopMessage14(
                ex.Message,
                NLUIMessageKind14.Error);
        }
    }

    private async void OpenLinkMeasurementsButton_Click(object sender, RoutedEventArgs e)
    {
        string? serial = _viewModel.Device.Serial;
        if (string.IsNullOrWhiteSpace(serial))
        {
            LinkTunnelMeasurementsStatus.Text = "Abre Configuración → LinkEngine en el teléfono. La apertura desde PC requiere ADB conectado.";
            return;
        }

        if (sender is not System.Windows.Controls.Button button) return;
        button.IsEnabled = false;
        try
        {
            string output = await _adb.ExecuteRawAsync(new[]
            {
                "-s", serial, "shell", "am", "start", "--user", "0", "-n",
                "com.linkcontrol.novora/com.linkcontrol.novora.MainActivity",
                "--es", "novora.page", "settings"
            });
            if (output.Contains("Error:", StringComparison.OrdinalIgnoreCase) ||
                output.Contains("Permission Denial", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(output.Trim());
            LinkTunnelMeasurementsStatus.Text = "Configuración de LE abierta en Android. Inicia la medición en el teléfono.";
        }
        catch (Exception)
        {
            LinkTunnelMeasurementsStatus.Text = "No se pudo abrir Android por ADB. Abre Configuración → LinkEngine directamente en el teléfono.";
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private void ToggleLinkEngineTechnicalDetails_Click(object sender, RoutedEventArgs e)
    {
        bool show = LinkEngineTechnicalDetailsPanel.Visibility != Visibility.Visible;
        LinkEngineTechnicalDetailsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        LinkEngineTechnicalDetailsButton.Content = show
            ? "OCULTAR DETALLES TÉCNICOS"
            : "MOSTRAR DETALLES TÉCNICOS";
    }

    private void PageHost_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (FindScrollViewer(e.OriginalSource as DependencyObject) is not { } viewer ||
            !NLScrollWheelRouter.TryGetNextVerticalOffset(
                viewer.VerticalOffset, viewer.ScrollableHeight, e.Delta, out double nextOffset))
            return;

        viewer.ScrollToVerticalOffset(nextOffset);
        e.Handled = true;
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is ScrollViewer viewer) return viewer;
            element = element switch
            {
                Visual or System.Windows.Media.Media3D.Visual3D => VisualTreeHelper.GetParent(element),
                FrameworkContentElement content => content.Parent,
                _ => null
            };
        }
        return null;
    }

    private void Configuration_Click(
        object sender,
        RoutedEventArgs e)
    {
        _ = FadeToPage14("Settings");
    }

    private async void NavigationButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button button &&
            button.Tag is string page &&
            !string.IsNullOrWhiteSpace(page))
        {
            await FadeToPage14(page);
        }
    }

    private void BrandThemeToggle14_Click(
        object sender,
        RoutedEventArgs e)
    {
        bool currentlyDark = !string.Equals(NLServiceTheme.CurrentTheme, NLServiceTheme.Light, StringComparison.OrdinalIgnoreCase);
        string next = currentlyDark ? NLServiceTheme.Light : NLServiceTheme.Dark;
        _viewModel.Theme = next;
        ApplyTheme14(next);
        AnimateThemeChange14(ShellRoot14);
        QueueSaveSelection14();
    }

    private void UpdateBrandThemePill14(string theme)
    {
        if (BrandThemeToggle14 == null || BrandThemeIcon14 == null || BrandThemeLabel14 == null)
        {
            return;
        }
        bool isDark = !string.Equals(theme, NLServiceTheme.Light, StringComparison.OrdinalIgnoreCase);
        if (isDark)
        {
            BrandThemeIcon14.Data = System.Windows.Media.Geometry.Parse("M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z");
            var iconBlue = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6B, 0x85, 0xFF));
            var borderBlue = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x43, 0x5E, 0xFF));
            BrandThemeIcon14.Fill = iconBlue;
            BrandThemeIcon14.Stroke = iconBlue;
            BrandThemeLabel14.Text = "Dark";
            BrandThemeLabel14.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE8, 0xED, 0xFF));
            BrandThemeToggle14.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x11, 0x18, 0x2E));
            BrandThemeToggle14.BorderBrush = borderBlue;
        }
        else
        {
            BrandThemeIcon14.Data = System.Windows.Media.Geometry.Parse("M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10z M12 1v2 M12 21v2 M4.22 4.22l1.42 1.42 M18.36 18.36l1.42 1.42 M1 12h2 M21 12h2 M4.22 19.78l1.42-1.42 M18.36 5.64l1.42-1.42");
            var amber = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD9, 0x77, 0x06));
            BrandThemeIcon14.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
            BrandThemeIcon14.Stroke = amber;
            BrandThemeLabel14.Text = "Light";
            BrandThemeLabel14.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x92, 0x40, 0x0E));
            BrandThemeToggle14.Background = System.Windows.Media.Brushes.White;
            BrandThemeToggle14.BorderBrush = amber;
        }
    }

    private void ShellTheme_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_shellInitialized14)
        {
            return;
        }

        ApplyTheme14(_viewModel.Theme);
        AnimateThemeChange14(ShellRoot14);
        QueueSaveSelection14();
    }

    private bool _applyingVisionProfile14;
    private string _customVideoBitrate14 = "8M";
    private int _customVideoTargetFps14 = 60;
    private int _customVideoMaxSize14 = 1920;
    private bool _customVideoLowLatency14 = true;
    private bool _customVideoDynamicPresentation14;

    private void ShellVideoOption_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_shellInitialized14 || _applyingVisionProfile14)
        {
            return;
        }

        if (sender is ComboBox combo && combo != VisionProfileCombo14)
            CaptureCustomVideoProfileFromUi14(switchToCustom: true);

        QueueVisionOutputSettingsSave14(applyAdvancedSettings: true);
    }

    private void VisionSaveCustomProfile_Click14(object sender, RoutedEventArgs e)
    {
        if (!_shellInitialized14) return;
        CaptureCustomVideoProfileFromUi14(switchToCustom: true);
        QueueVisionOutputSettingsSave14(applyAdvancedSettings: true);
        ShowTopMessage14(
            $"Perfil de video Personalizado guardado ({_customVideoMaxSize14} px · {_customVideoTargetFps14} FPS · {_customVideoBitrate14}).",
            NLUIMessageKind14.Success);
    }

    private void CaptureCustomVideoProfileFromUi14(bool switchToCustom)
    {
        _customVideoBitrate14 = _viewModel.Bitrate;
        _customVideoTargetFps14 = _viewModel.TargetFps;
        _customVideoMaxSize14 = _viewModel.MaxSize;
        _customVideoLowLatency14 = VisionLatencyOptimizationCheck14?.IsChecked ?? _dynamicVeLatencyOptimizationEnabledVE;
        _customVideoDynamicPresentation14 = VisionDynamicPresentationCheck14?.IsChecked ?? _dynamicVePresentationEnabledVE;
        if (switchToCustom && !string.Equals(_viewModel.VisionProfile, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            _applyingVisionProfile14 = true;
            try { _viewModel.VisionProfile = "Custom"; }
            finally { _applyingVisionProfile14 = false; }
        }
    }

    private void ShellMonitor_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (!_shellInitialized14)
        {
            return;
        }

        QueueVisionOutputSettingsSave14(applyAdvancedSettings: false);
    }

    private void OpenUserManualEs_Click(
        object sender,
        RoutedEventArgs e)
        => OpenUserManual14(
            Path.Combine(
                AppContext.BaseDirectory,
                "Manual",
                "NLManualUsuarioES.txt"));

    private void OpenUserManualEn_Click(
        object sender,
        RoutedEventArgs e)
        => OpenUserManual14(
            Path.Combine(
                AppContext.BaseDirectory,
                "Manual",
                "NLUserManualEN.txt"));

    private void OpenUserManual14(
        string path)
    {
        if (!File.Exists(path))
        {
            ShowTopMessage14(
                "No se encontró el manual instalado.",
                NLUIMessageKind14.Warning);

            return;
        }

        try
        {
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path)
                {
                    UseShellExecute = true
                });
        }
        catch (Exception ex)
        {
            ShowTopMessage14(
                ex.Message,
                NLUIMessageKind14.Error);
        }
    }

    private void VisionProfile_SelectionChanged14(object sender, SelectionChangedEventArgs e)
    {
        if (!_shellInitialized14 || _applyingVisionProfile14) return;
        if (VisionProfileCombo14.SelectedValue is not string selected ||
            !Enum.TryParse<VisionEngine.Performance.VEProfile>(selected, out var profile)) return;
        _applyingVisionProfile14 = true;
        try
        {
            var unified = VisionEngine.Performance.VEProfileOptions.CreateVE(profile);
            if (profile == VisionEngine.Performance.VEProfile.Custom)
            {
                _viewModel.VisionProfile = "Custom";
                _viewModel.Bitrate = _customVideoBitrate14;
                _viewModel.TargetFps = _customVideoTargetFps14;
                _viewModel.MaxSize = _customVideoMaxSize14;
                if (VisionLatencyOptimizationCheck14 is not null)
                    VisionLatencyOptimizationCheck14.IsChecked = _customVideoLowLatency14;
                if (VisionDynamicPresentationCheck14 is not null)
                    VisionDynamicPresentationCheck14.IsChecked = _customVideoDynamicPresentation14;
            }
            else
            {
                NLServiceVideoProfile.ApplyVE(_viewModel, profile);
            }
            _visionEngineVE?.RuntimeVE.PerformanceVE.SetProfileVE(unified.PerformanceProfile);
            _visionEngineVE?.RuntimeVE.NvidiaVE.SetProfileVE(unified.ToLegacyNvidiaVE());
            RecalculateOutputProfile14();
        }
        finally
        {
            _applyingVisionProfile14 = false;
        }
        if (_shellInitialized14) QueueSaveSelection14();
        _androidControlRevision++;
        QueueAndroidControlSnapshot();
        if (_shellInitialized14)
            ShowTopMessage14(
                profile == VisionEngine.Performance.VEProfile.Custom
                    ? "Perfil Personalizado restaurado. Se aplica al iniciar o reconectar la transmisión."
                    : "Perfil de VisionEngine preparado. Se aplica al iniciar o reconectar la transmisión.",
                NLUIMessageKind14.Info);
    }

    private async void InstallUpdateBanner_Click(
        object sender,
        RoutedEventArgs e)
    {
        await InstallOfficialRelease14Async();
    }

    private void ShellViewModel_PropertyChanged14(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (!_shellInitialized14)
        {
            return;
        }

        if (string.Equals(
                e.PropertyName,
                nameof(NLViewModelMain.Theme),
                StringComparison.Ordinal))
        {
            ApplyTheme14(_viewModel.Theme);
        }
    }

    private async Task RefreshDevicesAsync(
        bool force = false)
    {
        _refreshCts14?.Cancel();
        _refreshCts14?.Dispose();
        _refreshCts14 = new CancellationTokenSource();

        CancellationToken cancellationToken =
            _refreshCts14.Token;

        try
        {
            _viewModel.ConnectionStatus =
                "Buscando dispositivos...";

            IReadOnlyList<NLModelDeviceInfo> devices =
                await _adb.GetDevicesAsync(
                    cancellationToken,
                    forceRefresh: force);

            _viewModel.Devices =
                devices;

            string? savedSerial = _settingsService.Load().SelectedDeviceSerial;
            NLModelDeviceInfo? selected =
                devices.FirstOrDefault(
                    device =>
                        string.Equals(
                            device.Serial,
                            _viewModel.Device.Serial,
                            StringComparison.OrdinalIgnoreCase));

            selected ??= devices.FirstOrDefault(device =>
                string.Equals(device.Serial, savedSerial, StringComparison.OrdinalIgnoreCase));

            // Sin dispositivo predeterminado: si no coincide el seleccionado ni el guardado, no se elige otro teléfono.
            _viewModel.Device =
                selected ??
                new NLModelDeviceInfo();

            _viewModel.RefreshOutputCapabilityOptions();
            RecalculateOutputProfile14();
            UpdateRuntimeButtons();

            _viewModel.ConnectionStatus =
                _viewModel.Device.Connected
                    ? $"Conectado: {_viewModel.Device.FriendlyName}"
                    : "Sin dispositivo Android.";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _viewModel.ConnectionStatus =
                $"ADB no disponible: {ex.Message}";
        }
    }

    private void QueueSaveSelection14()
        => SaveSettingsFromViewModel14();

    private void QueueVisionOutputSettingsSave14(bool applyAdvancedSettings)
    {
        _ = Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.DataBind,
            new Action(() =>
            {
                if (!_shellInitialized14 || _closing) return;
                RecalculateOutputProfile14();
                if (applyAdvancedSettings) ApplyAdvancedVisionSettingsVE();
                SaveSettingsFromViewModel14();
            }));
    }

    private void LoadSettingsToViewModel14()
    {
        NLServiceNovoraSettings settings =
            _settingsService.Load();

        _viewModel.Theme = settings.Theme;
        _viewModel.VideoPresentationMode =
            settings.VideoPresentationMode;
        _viewModel.Bitrate =
            settings.Bitrate;
        _viewModel.TargetFps =
            settings.TargetFps;
        _viewModel.MaxSize =
            settings.MaxSize;
        _viewModel.SelectedAudioOutput =
            settings.SelectedAudioOutput;
        _viewModel.AudioEnabled =
            settings.AudioEnabled;
        _viewModel.IntegrationClipboardEnabled =
            settings.IntegrationClipboardEnabled;
        _viewModel.IntegrationFileTransferEnabled =
            settings.IntegrationFileTransferEnabled;
        _viewModel.IntegrationDragDropEnabled =
            settings.IntegrationDragDropEnabled;
        _viewModel.IntegrationApplicationsEnabled =
            settings.IntegrationApplicationsEnabled;
        _viewModel.IntegrationNotificationsEnabled =
            settings.IntegrationNotificationsEnabled;
        _viewModel.IntegrationDynamicResizeEnabled =
            settings.IntegrationDynamicResizeEnabled;
        _viewModel.ExInEnabled = settings.ExInEnabled;
        HomePerformanceSessionCheck14.IsChecked = settings.PerformanceSessionEnabled;
        _customVideoBitrate14 = settings.CustomVideoBitrate;
        _customVideoTargetFps14 = settings.CustomVideoTargetFps;
        _customVideoMaxSize14 = settings.CustomVideoMaxSize;
        _customVideoLowLatency14 = settings.CustomVideoLowLatency;
        _customVideoDynamicPresentation14 = settings.CustomVideoDynamicPresentation;
        _viewModel.VisionProfile =
            settings.VisionProfile;
        if (string.Equals(settings.VisionProfile, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            if (VisionLatencyOptimizationCheck14 is not null)
                VisionLatencyOptimizationCheck14.IsChecked = settings.CustomVideoLowLatency;
            if (VisionDynamicPresentationCheck14 is not null)
                VisionDynamicPresentationCheck14.IsChecked = settings.CustomVideoDynamicPresentation;
        }
        LoadExperimentalNetworkSettings14(settings);
        ApplyAdvancedVisionSettingsVE();

        _viewModel.Monitors =
            _monitorService.GetMonitors();

        _viewModel.SelectedMonitor =
            _viewModel.Monitors.FirstOrDefault(
                monitor =>
                    string.Equals(
                        monitor.DeviceName,
                        settings.SelectedMonitorDeviceName,
                        StringComparison.OrdinalIgnoreCase)) ??
            _viewModel.Monitors.FirstOrDefault();

        _viewModel.RefreshAudioOutputOptions(
            _paths);

        RecalculateOutputProfile14();
    }

    private void SaveSettingsFromViewModel14()
    {
        NLServiceNovoraSettings settings = _settingsService.Load();
        settings.Theme = _viewModel.Theme;
        settings.VideoPresentationMode = _viewModel.VideoPresentationMode;
        settings.Bitrate = _viewModel.Bitrate;
        settings.TargetFps = _viewModel.TargetFps;
        settings.MaxSize = _viewModel.MaxSize;
        settings.SelectedAudioOutput = _viewModel.SelectedAudioOutput;
        settings.AudioEnabled = _viewModel.AudioEnabled;
        settings.SelectedMonitorLabel = _viewModel.SelectedMonitor?.DisplayLabel;
        settings.SelectedMonitorDeviceName = _viewModel.SelectedMonitor?.DeviceName;
        if (!string.IsNullOrWhiteSpace(_viewModel.Device.Serial))
            settings.SelectedDeviceSerial = _viewModel.Device.Serial;
        settings.IntegrationClipboardEnabled = _viewModel.IntegrationClipboardEnabled;
        settings.IntegrationFileTransferEnabled = _viewModel.IntegrationFileTransferEnabled;
        settings.IntegrationDragDropEnabled = _viewModel.IntegrationDragDropEnabled;
        settings.IntegrationApplicationsEnabled = _viewModel.IntegrationApplicationsEnabled;
        settings.IntegrationNotificationsEnabled = _viewModel.IntegrationNotificationsEnabled;
        settings.IntegrationDynamicResizeEnabled = _viewModel.IntegrationDynamicResizeEnabled;
        settings.ExInEnabled = _viewModel.ExInEnabled;
        settings.VisionProfile = _viewModel.VisionProfile;
        settings.CustomVideoBitrate = _customVideoBitrate14;
        settings.CustomVideoTargetFps = _customVideoTargetFps14;
        settings.CustomVideoMaxSize = _customVideoMaxSize14;
        settings.CustomVideoLowLatency = _customVideoLowLatency14;
        settings.CustomVideoDynamicPresentation = _customVideoDynamicPresentation14;
        _settingsService.Save(settings);
    }

    private void RecalculateOutputProfile14()
    {
        if (!_viewModel.Device.Connected ||
            string.IsNullOrWhiteSpace(
                _viewModel.Device.Serial))
        {
            _viewModel.NLModelOutputProfile =
                null;

            return;
        }

        _viewModel.NLModelOutputProfile =
            _outputProfileService.Calculate(
                _viewModel.Device,
                _viewModel.SelectedMonitor,
                _viewModel.Bitrate,
                _viewModel.TargetFps,
                _viewModel.MaxSize);
    }

    private void ApplyTheme14(
        string? theme)
    {
        string selected = string.Equals(theme, NLServiceTheme.Light, StringComparison.OrdinalIgnoreCase)
            ? NLServiceTheme.Light
            : NLServiceTheme.Dark;
        if (string.Equals(_pendingTheme14, selected, StringComparison.Ordinal))
            return;
        if (!IsLoaded || string.Equals(NLServiceTheme.CurrentTheme, selected, StringComparison.Ordinal))
        {
            _pendingTheme14 = null;
            NLServiceTheme.Apply(selected);
            UpdateBrandThemePill14(selected);
            return;
        }

        UpdateBrandThemePill14(selected);
        _pendingTheme14 = selected;
        TitleBar14.BeginAnimation(OpacityProperty, null);
        TopNavigationBorder14.BeginAnimation(OpacityProperty, null);
        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(75));
        fadeOut.Completed += (_, _) =>
        {
            if (!string.Equals(_pendingTheme14, selected, StringComparison.Ordinal))
                return;
            NLServiceTheme.Apply(selected);
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(75));
            fadeIn.Completed += (_, _) =>
            {
                TitleBar14.BeginAnimation(OpacityProperty, null);
                TopNavigationBorder14.BeginAnimation(OpacityProperty, null);
                _pendingTheme14 = null;
            };
            TitleBar14.BeginAnimation(OpacityProperty, fadeIn);
            TopNavigationBorder14.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(75)));
        };
        TitleBar14.BeginAnimation(OpacityProperty, fadeOut);
        TopNavigationBorder14.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(75)));
    }

    private void ShowTopMessage14(
        string message,
        NLUIMessageKind14 kind = NLUIMessageKind14.Info)
    {
        TopMessageText14.Text =
            message;

        TopMessageDot14.Fill =
            kind switch
            {
                NLUIMessageKind14.Success =>
                    FindResource("GreenBrush") as System.Windows.Media.Brush,

                NLUIMessageKind14.Warning =>
                    FindResource("OrangeBrush") as System.Windows.Media.Brush,

                NLUIMessageKind14.Error =>
                    FindResource("DangerForegroundBrush") as System.Windows.Media.Brush,

                _ =>
                    FindResource("BlueBrush") as System.Windows.Media.Brush
            };
    }



    private void ApplyGamepadShell14(
        ExInStatus status)
    {
        GamepadStatusText14.Text =
            string.IsNullOrWhiteSpace(status.LastError)
                ? status.Message
                : $"{status.Message} - {status.LastError}";

        GamepadCountText14.Text =
            $"Mandos conectados: {status.ConnectedGamepads} - Reportes enviados: {status.ReportsSent:N0}";

        ExInLiveSnapshot? live = _exInEngine?.LiveSnapshot;
        ExInDevice? device = live?.Device;
        ExInState raw = live?.State ?? default;
        ExInState corrected = live?.CorrectedState ?? default;
        string? profileKey = device?.Identity?.ProfileKey;
        ExInDiagnosticStatus? diagnostic = profileKey is null
            ? null : status.Diagnostics.FirstOrDefault(value => value.ProfileKey == profileKey);
        ExInBatteryStatus? battery = profileKey is null
            ? null : status.Batteries.FirstOrDefault(value => value.ProfileKey == profileKey);
        ExInDynamicCalibrationView14.UpdateBatteryVE(battery);
        ExInInputMode mode = _exInEngine?.Manager.ModeVE ?? ExInInputMode.Game;
        bool available = device is not null && !_exInUiApplyingVE && !_androidControlApplying;
        bool calibrating = live?.Calibrating == true;
        bool canCalibrate = available && _exInEngine?.Manager.IsPrivacyProtectedVE != true;

        ExInIdentityText14.Text = device is null
            ? "Sin control físico"
            : $"{device.Identity?.Family ?? ExInControllerFamily.Generic} · {device.Name}\n" +
              $"{live?.Calibration?.ConnectionType ?? "Conexión no reportada"} · " +
              (device.Identity?.Family == ExInControllerFamily.DualShock4
                  ? "Juego · puntero · navegación · touchpad"
                  : "Juego · puntero · navegación");
        ApplyExInCalibrationProgressVE(live);
        static int AxisVE(short value) => (int)Math.Round(value / 32767d * 100);
        static int TriggerVE(short value) => (int)Math.Round(Math.Max(0, (int)value) / 32767d * 100);
        ExInAxesText14.Text =
            $"ENTRADA   L {AxisVE(raw.LeftX),4}/{AxisVE(raw.LeftY),4}  R {AxisVE(raw.RightX),4}/{AxisVE(raw.RightY),4}  T {TriggerVE(raw.LeftTrigger),3}/{TriggerVE(raw.RightTrigger),3}\n" +
            $"APLICADO  L {AxisVE(corrected.LeftX),4}/{AxisVE(corrected.LeftY),4}  R {AxisVE(corrected.RightX),4}/{AxisVE(corrected.RightY),4}  T {TriggerVE(corrected.LeftTrigger),3}/{TriggerVE(corrected.RightTrigger),3}";
        ExInHealthText14.Text = diagnostic is null
            ? "Diagnóstico no ejecutado"
            : $"{diagnostic.Classification} · {diagnostic.Explanation}";
        ExInBatteryText14.Text = battery is null
            ? "Batería no reportada"
            : battery.Percent is int percent ? $"{battery.State} · {percent}%" : battery.State.ToString();

        // The active mode stays enabled: a disabled button renders at 45% opacity, which made
        // the selected mode look faded instead of highlighted. Clicking it again is a no-op.
        ExInGameModeButton14.IsEnabled = available && !calibrating;
        ExInUiModeButton14.IsEnabled = available && !calibrating;
        int pointerSensitivity = (int)Math.Round((_exInEngine?.Manager.PointerSensitivityVE ?? .5d) * 100d);
        int gameStickSensitivity = (int)Math.Round((_exInEngine?.Manager.GameStickSensitivityVE ?? 1d) * 100d);
        _exInSlidersApplyingVE = true;
        try
        {
            if (Math.Abs(ExInPointerSensitivitySlider14.Value - pointerSensitivity) >= .5)
                ExInPointerSensitivitySlider14.Value = pointerSensitivity;
            if (Math.Abs(ExInGameStickSensitivitySlider14.Value - gameStickSensitivity) >= .5)
                ExInGameStickSensitivitySlider14.Value = gameStickSensitivity;
        }
        finally
        {
            _exInSlidersApplyingVE = false;
        }
        ExInPointerSensitivityText14.Text = $"{pointerSensitivity}% · UI";
        ExInPointerSensitivitySlider14.IsEnabled = available && !calibrating;
        ExInGameStickSensitivityText14.Text = $"{gameStickSensitivity}% · Juego";
        ExInGameStickSensitivitySlider14.IsEnabled = available && !calibrating;
        ExInWindowsCalibrationButton14.IsEnabled = available && !calibrating;
        ExInCalibrationStartButton14.IsEnabled = canCalibrate && !calibrating;
        ExInCalibrationFinishButton14.IsEnabled = canCalibrate && calibrating && live?.CalibrationProgress?.Complete == true;
        ExInCalibrationResetButton14.IsEnabled = canCalibrate && (live?.Calibrated == true || calibrating);
        ExInCalibrationResetButton14.Content = calibrating ? "CANCELAR" : "RESTABLECER";
        ExInGameModeButton14.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty,
            mode == ExInInputMode.Game ? "InputSelectedBackgroundBrush" : "PanelBrush2");
        ExInUiModeButton14.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty,
            mode == ExInInputMode.Ui ? "InputSelectedBackgroundBrush" : "PanelBrush2");
        ExInGameModeButton14.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty,
            mode == ExInInputMode.Game ? "BlueBrush" : "BorderBrush");
        ExInUiModeButton14.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty,
            mode == ExInInputMode.Ui ? "BlueBrush" : "BorderBrush");
        ApplyExInVibrationUi14(calibrating);
        ApplyExInPaddleMappingsUiVE(!calibrating && !_exInUiApplyingVE && !_androidControlApplying);
        ApplyExInSelectionUiVE(!_exInUiApplyingVE && !_androidControlApplying, calibrating);
        SyncDynamicExInState14(status);
    }

    private static ExInPaddleMappings ParseExInPaddleMappings14(NLServiceNovoraSettings settings)
    {
        static ExInButtons Parse(string? value)
            => Enum.TryParse<ExInButtons>(value?.Trim(), ignoreCase: true, out ExInButtons button) &&
               ExInPaddleMappings.IsAssignableVE(button)
                ? button
                : ExInButtons.None;

        return new ExInPaddleMappings(
            Parse(settings.ExInPaddleP1),
            Parse(settings.ExInPaddleP2),
            Parse(settings.ExInPaddleP3),
            Parse(settings.ExInPaddleP4));
    }

    private void SaveExInPaddleMappingsToSettings14(ExInPaddleMappings mappings)
    {
        NLServiceNovoraSettings snapshot = _settingsService.Load();
        snapshot.ExInPaddleP1 = mappings.P1.ToString();
        snapshot.ExInPaddleP2 = mappings.P2.ToString();
        snapshot.ExInPaddleP3 = mappings.P3.ToString();
        snapshot.ExInPaddleP4 = mappings.P4.ToString();
        _settingsService.Save(snapshot);
    }

    private void ApplyExInVibrationUi14(bool calibrating)
    {
        if (ExInVibrationEnabledCheck14 is null || ExInVibrationIntensitySlider14 is null ||
            ExInVibrationIntensityText14 is null || ExInVibrationTestButton14 is null)
            return;

        bool enabled = _exInEngine?.Manager.VibrationEnabledVE ?? true;
        int intensity = _exInEngine?.Manager.VibrationIntensityVE ?? 100;
        _exInSlidersApplyingVE = true;
        try
        {
            ExInVibrationEnabledCheck14.IsChecked = enabled;
            if (Math.Abs(ExInVibrationIntensitySlider14.Value - intensity) >= .5)
                ExInVibrationIntensitySlider14.Value = intensity;
        }
        finally
        {
            _exInSlidersApplyingVE = false;
        }
        ExInVibrationEnabledCheck14.IsEnabled = !calibrating;
        ExInVibrationIntensitySlider14.IsEnabled = !calibrating && enabled;
        ExInVibrationIntensityText14.Text = enabled ? $"{intensity}% · Vibración" : "Desactivada · Vibración";
        ExInVibrationTestButton14.IsEnabled = !calibrating && enabled && intensity > 0;
    }

    private void ExInVibration_Changed14(object sender, RoutedEventArgs e)
    {
        if (_exInEngine is null || _exInSlidersApplyingVE) return;
        bool enabled = ExInVibrationEnabledCheck14?.IsChecked == true;
        int intensity = Math.Clamp((int)Math.Round(ExInVibrationIntensitySlider14?.Value ?? 100d), 0, 100);
        _exInEngine.Manager.SetVibrationConfigVE(enabled, intensity);
        NLServiceNovoraSettings snapshot = _settingsService.Load();
        snapshot.ExInVibrationEnabled = enabled;
        snapshot.ExInVibrationIntensity = intensity;
        _settingsService.Save(snapshot);
        ApplyExInVibrationUi14(calibrating: _exInEngine.LiveSnapshot.Calibrating);
    }

    private void ExInVibrationIntensity_ValueChanged14(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_exInEngine is null || _exInSlidersApplyingVE) return;
        bool enabled = ExInVibrationEnabledCheck14?.IsChecked == true;
        int intensity = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        _exInEngine.Manager.SetVibrationConfigVE(enabled, intensity);
        NLServiceNovoraSettings snapshot = _settingsService.Load();
        snapshot.ExInVibrationEnabled = enabled;
        snapshot.ExInVibrationIntensity = intensity;
        _settingsService.Save(snapshot);
        if (ExInVibrationIntensityText14 is not null)
            ExInVibrationIntensityText14.Text = enabled ? $"{intensity}% · Vibración" : "Desactivada · Vibración";
        if (ExInVibrationTestButton14 is not null)
            ExInVibrationTestButton14.IsEnabled = !_exInEngine.LiveSnapshot.Calibrating && enabled && intensity > 0;
    }

    private void ExInVibrationTest_Click14(object sender, RoutedEventArgs e)
    {
        if (_exInEngine is null) return;
        if (_exInEngine.Manager.TryTestVibrationVE())
            ShowTopMessage14("Vibración de prueba enviada al mando.", NLUIMessageKind14.Success);
        else
            ShowTopMessage14("Conecta un mando compatible con vibración activa para probarla.", NLUIMessageKind14.Warning);
    }

    private IEnumerable<ComboBox> ExInPaddleMappingControlsVE()
    {
        yield return ExInP1MappingComboBox14;
        yield return ExInP2MappingComboBox14;
        yield return ExInP3MappingComboBox14;
        yield return ExInP4MappingComboBox14;
    }

    private void ApplyExInPaddleMappingsUiVE(bool enabled)
    {
        ExInPaddleMappings mappings = _exInEngine?.Manager.PaddleMappingsVE ?? ExInPaddleMappings.DefaultVE;
        _exInPaddleMappingsApplyingVE = true;
        try
        {
            foreach (ComboBox comboBox in ExInPaddleMappingControlsVE())
            {
                comboBox.IsEnabled = enabled;
                if (comboBox.Tag is not string tag || !Enum.TryParse(tag, out ExInPaddle paddle)) continue;
                comboBox.SelectedItem = ExInPaddleTargetsVE.FirstOrDefault(option => option.Button == mappings.GetVE(paddle))
                    ?? ExInPaddleTargetsVE[0];
            }
            if (ExInSavePaddlesButton14 is not null)
                ExInSavePaddlesButton14.IsEnabled = enabled;
        }
        finally
        {
            _exInPaddleMappingsApplyingVE = false;
        }

        ExInPaddleSupportText14.Text = enabled
            ? "P1–P4 se guardan de forma persistente y se aplican al instante al mando (solo Xbox Elite Series 2)."
            : "Termina la calibración para configurar los pads traseros P1–P4.";
    }

    private void ExInPaddleMapping_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_exInPaddleMappingsApplyingVE || sender is not ComboBox comboBox ||
            comboBox.Tag is not string tag || !Enum.TryParse(tag, out ExInPaddle paddle) ||
            comboBox.SelectedItem is not ExInPaddleTargetOption option)
            return;

        if (_exInEngine?.Manager.TrySetPaddleMappingVE(paddle, option.Button) == true)
        {
            SaveExInPaddleMappingsToSettings14(_exInEngine.Manager.PaddleMappingsVE);
            _androidControlRevision++;
            ShowTopMessage14($"{paddle} ahora repite {option.Label}.", NLUIMessageKind14.Success);
            if (_exInEngine is not null) ApplyGamepadShell14(_exInEngine.Status);
            QueueAndroidControlSnapshot();
            return;
        }

        ShowTopMessage14("No se pudo guardar la asignación del paddle.", NLUIMessageKind14.Error);
        if (_exInEngine is not null) ApplyGamepadShell14(_exInEngine.Status);
    }

    private void ExInSavePaddles_Click14(object sender, RoutedEventArgs e)
    {
        if (_exInEngine is null) return;
        bool allSaved = true;
        foreach (ComboBox comboBox in ExInPaddleMappingControlsVE())
        {
            if (comboBox.Tag is not string tag || !Enum.TryParse(tag, out ExInPaddle paddle) ||
                comboBox.SelectedItem is not ExInPaddleTargetOption option)
                continue;
            if (!_exInEngine.Manager.TrySetPaddleMappingVE(paddle, option.Button))
                allSaved = false;
        }

        SaveExInPaddleMappingsToSettings14(_exInEngine.Manager.PaddleMappingsVE);
        _androidControlRevision++;
        ShowTopMessage14(
            allSaved
                ? "Configuración de pads traseros (P1–P4) guardada."
                : "Se guardó la configuración local, pero no se pudo actualizar el archivo del mando.",
            allSaved ? NLUIMessageKind14.Success : NLUIMessageKind14.Warning);
        ApplyGamepadShell14(_exInEngine.Status);
        QueueAndroidControlSnapshot();
    }

    private void ApplyExInCalibrationProgressVE(ExInLiveSnapshot? live)
    {
        ExInCalibrationProgress progress = live?.CalibrationProgress ??
            (live?.Calibrated == true ? new(100, 100, 100, 100) : new(0, 0, 0, 0));
        ExInDynamicCalibrationView14.UpdateVE(live);
        ExInCalibrationOverallProgress14.Value = progress.Overall;
        ExInCalibrationOverallText14.Text = $"{progress.Overall}%";
        ExInCalibrationLeftProgress14.Value = progress.LeftStick;
        ExInCalibrationRightProgress14.Value = progress.RightStick;
        ExInCalibrationLeftTriggerProgress14.Value = progress.LeftTrigger;
        ExInCalibrationRightTriggerProgress14.Value = progress.RightTrigger;
        ExInCalibrationLeftText14.Text = $"{progress.LeftStick}%";
        ExInCalibrationRightText14.Text = $"{progress.RightStick}%";
        ExInCalibrationLeftTriggerText14.Text = $"{progress.LeftTrigger}%";
        ExInCalibrationRightTriggerText14.Text = $"{progress.RightTrigger}%";
        ExInCalibrationGuideText14.Text = live?.Calibrating == true
            ? progress.Complete
                ? "Recorrido completo. Las aplicaciones siguen bloqueadas: suelta el mando y pulsa GUARDAR."
                : NextExInCalibrationStepVE(progress) + " Las aplicaciones están bloqueadas."
            : live?.Calibrated == true
                ? "Perfil activo para este mando. Puedes repetirlo o restablecerlo."
                : "Deja sticks y gatillos en reposo y pulsa INICIAR.";
        if (live?.Calibrating == true)
        {
            ExInCalibrationFinishButton14.IsEnabled = CanApplyExInCalibrationVE() && progress.Complete;
            ExInCalibrationResetButton14.IsEnabled = CanApplyExInCalibrationVE();
        }
    }

    private static string NextExInCalibrationStepVE(ExInCalibrationProgress progress)
        => progress.LeftStick < 90 ? "Paso 1 de 4: gira el stick izquierdo por todo el borde." :
           progress.RightStick < 90 ? "Paso 2 de 4: gira el stick derecho por todo el borde." :
           progress.LeftTrigger < 90 ? "Paso 3 de 4: presiona y suelta el gatillo izquierdo." :
           "Paso 4 de 4: presiona y suelta el gatillo derecho.";

    private async void ExInGameMode_Click(object sender, RoutedEventArgs e)
        => await SetExInModeFromUiVEAsync(ExInInputMode.Game);

    private async void ExInUiMode_Click(object sender, RoutedEventArgs e)
        => await SetExInModeFromUiVEAsync(ExInInputMode.Ui);

    private void ExInPointerSensitivity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_exInEngine is null || _exInSlidersApplyingVE || _dynamicSlidersApplying14) return;
        double value = e.NewValue / 100d;
        _exInEngine.Manager.SetPointerSensitivityVE(value);
        NLServiceNovoraSettings snapshot = _settingsService.Load();
        snapshot.ExInPointerSensitivity = (int)Math.Round(e.NewValue);
        _settingsService.Save(snapshot);
        ExInPointerSensitivityText14.Text = $"{e.NewValue:0}% · UI";
        _dynamicSlidersApplying14 = true;
        try { SetSliderAndLabel14(DynamicUiStickSensSlider14, DynamicUiStickSensText14, snapshot.ExInPointerSensitivity); }
        finally { _dynamicSlidersApplying14 = false; }
    }

    private void ExInGameStickSensitivity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_exInEngine is null || _exInSlidersApplyingVE || _dynamicSlidersApplying14) return;
        _exInEngine.Manager.SetGameStickSensitivityVE(e.NewValue / 100d);
        NLServiceNovoraSettings snapshot = _settingsService.Load();
        snapshot.ExInGameStickSensitivity = (int)Math.Round(e.NewValue);
        _settingsService.Save(snapshot);
        ExInGameStickSensitivityText14.Text = $"{e.NewValue:0}% · Juego";
        _dynamicSlidersApplying14 = true;
        try { SetSliderAndLabel14(DynamicStickSensSlider14, DynamicStickSensText14, snapshot.ExInGameStickSensitivity); }
        finally { _dynamicSlidersApplying14 = false; }
    }

    private void ExInWindowsCalibration_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("control.exe", "joy.cpl") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowTopMessage14($"No fue posible abrir la calibración de Windows: {ex.Message}", NLUIMessageKind14.Error);
        }
    }

    private async Task SetExInModeFromUiVEAsync(ExInInputMode mode)
    {
        if (_exInEngine is null || _exInUiApplyingVE || _androidControlApplying) return;
        if (_exInEngine.Manager.ModeVE == mode) return;
        _exInUiApplyingVE = true;
        ApplyGamepadShell14(_exInEngine.Status);
        try
        {
            ExInModeResult result = await _exInEngine.Manager.SetModeAsync(mode);
            if (result.Success)
            {
                NLServiceNovoraSettings snapshot = _settingsService.Load();
                snapshot.ExInInputMode = mode == ExInInputMode.Ui ? "Ui" : "Game";
                _settingsService.Save(snapshot);
                _androidControlRevision++;
            }
            else _viewModel.ConnectionStatus = result.Message;
        }
        catch (Exception ex) { _viewModel.ConnectionStatus = "ExInEngine: " + ex.Message; }
        finally
        {
            _exInUiApplyingVE = false;
            ApplyGamepadShell14(_exInEngine.Status);
            QueueAndroidControlSnapshot();
        }
    }

    private void ExInCalibrationStart_Click(object sender, RoutedEventArgs e)
        => ApplyExInCalibrationUiVE(CanApplyExInCalibrationVE() && _exInEngine?.Manager.BeginCalibrationVE() == true, "No se pudo iniciar la calibración.", incrementRevision: true);

    private void ExInCalibrationFinish_Click(object sender, RoutedEventArgs e)
        => ApplyExInCalibrationUiVE(CanApplyExInCalibrationVE() && _exInEngine?.Manager.FinishCalibrationVE() == true, "El recorrido capturado fue insuficiente.", incrementRevision: true);

    private void ExInCalibrationReset_Click(object sender, RoutedEventArgs e)
    {
        if (!CanApplyExInCalibrationVE()) return;
        if (MessageBox.Show(this,
                "Se eliminará la calibración actual del control. ¿Quieres restablecerla?",
                "Restablecer calibración",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _exInEngine?.Manager.ResetCalibrationVE();
        _androidControlRevision++;
        if (_exInEngine is not null) ApplyGamepadShell14(_exInEngine.Status);
        QueueAndroidControlSnapshot();
        ShowTopMessage14("Calibración restablecida.", NLUIMessageKind14.Success);
    }

    private bool CanApplyExInCalibrationVE()
        => !_exInUiApplyingVE && !_androidControlApplying &&
           _exInEngine?.Manager.IsPrivacyProtectedVE == false;

    private void ApplyExInCalibrationUiVE(bool success, string failureMessage, bool incrementRevision)
    {
        if (success && incrementRevision) _androidControlRevision++;
        if (!success) _viewModel.ConnectionStatus = failureMessage;
        if (_exInEngine is not null) ApplyGamepadShell14(_exInEngine.Status);
        QueueAndroidControlSnapshot();
    }

    private void ApplyIntegrationShell14(
        VEIntegrationStatus status)
    {
        VEIntegrationCapabilities c =
            status.Capabilities;

        string[] active =
        {
            c.Clipboard ? "Clipboard" : string.Empty,
            c.FileTransfer ? "Archivos" : string.Empty,
            c.DragDrop ? "Drag & Drop" : string.Empty,
            c.DynamicResize ? "Resize" : string.Empty,
            c.Camera ? "Camara" : string.Empty,
            c.AndroidMicrophone ? "Microfono Android" : string.Empty,
            c.PcMicrophoneToAndroid ? "Microfono PC -> Android" : string.Empty
        };

        IntegrationStatusText14.Text =
            string.Join(
                " - ",
                active.Where(
                    item =>
                        !string.IsNullOrWhiteSpace(item)));
    }

    private void ApplyNvidiaShell14(
        NLNVIDIAStatus status)
    {
        NLNVIDIACapabilities c =
            status.Capabilities;

        NvidiaStatusTitle14.Text =
            status.Message;

        NvidiaStatusDot14.Fill =
            status.Pipeline.UseNvdec
                ? FindResource("GreenBrush") as System.Windows.Media.Brush
                : FindResource("MutedBrush") as System.Windows.Media.Brush;

        NvidiaCapabilitiesText14.Text =
            $"CUDA inicializada: {(c.CudaInitialized ? "Si" : "No")} - " +
            $"API NVDEC detectada: {(c.NvdecApiAvailable ? "Si" : "No")} - " +
            $"API NVENC detectada: {(c.NvencApiAvailable ? "Si" : "No")}";

        NvidiaBackendText14.Text =
            $"Backend: {c.Backend}";

        NvidiaPipelineText14.Text =
            (status.Pipeline.UseNvdec ? "NVDEC activo · salida en CPU. " : "NVDEC no activo. ") +
            "Zero-copy, NVENC, RTX Video y FRUC no implementados.";
    }




    private void ShellGamepad_StatusChangedVE(
        object? sender,
        ExInStatus status)
    {
        if (_closing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return;
            ApplyGamepadShell14(status);
            AndroidEngineStateChanged();
            QueueAndroidControlSnapshot();
        });
    }

    private void ShellGamepad_LiveSnapshotChangedVE(object? sender, ExInLiveSnapshot snapshot)
    {
        if (_closing) return;
        Interlocked.Exchange(ref _pendingExInLiveSnapshotVE, snapshot);
        QueueExInLiveFrameVE();
    }

    private void QueueExInLiveFrameVE()
    {
        if (Interlocked.CompareExchange(ref _exInLiveUpdateQueuedVE, 1, 0) != 0) return;
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() =>
        {
            try
            {
                ExInLiveSnapshot? latest = Interlocked.Exchange(ref _pendingExInLiveSnapshotVE, null);
                if (!_closing && latest is not null) ApplyExInCalibrationProgressVE(latest);
            }
            finally
            {
                Interlocked.Exchange(ref _exInLiveUpdateQueuedVE, 0);
                if (!_closing && Volatile.Read(ref _pendingExInLiveSnapshotVE) is not null)
                    QueueExInLiveFrameVE();
            }
        }));
    }

    private void ShellGamepad_BatteryAlertVE(
        object? sender,
        ExInBatteryAlert alert)
    {
        if (_closing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return;
            _androidExInBatteryAlert = alert;
            _androidExInBatteryAlertSequence++;
            _androidControlRevision++;
            QueueAndroidControlSnapshot();
        });
    }

    private void ShellIntegration_StatusChangedVE(
        object? sender,
        VEIntegrationStatus status)
    {
        if (_closing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return;
            ApplyIntegrationShell14(status);
        });
    }

    private void ShellNvidia_StatusChangedVE(
        object? sender,
        NLNVIDIAStatus status)
    {
        if (_closing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;

        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_closing) return;
            ApplyNvidiaShell14(status);
        });
    }

    private async void WifiAdb_Click(
        object sender,
        RoutedEventArgs e)
    {
        await PrepareVisionLanFallbackVEAsync();
    }

    private void InitializeLanguage14()
    {
        NLServiceNovoraSettings settings = _settingsService.Load();
        NLLocalization.SetLanguage(settings.Language);
        if (LanguageSelector14 is not null)
        {
            string lang = NLLocalization.CurrentLanguage;
            LanguageSelector14.SelectedIndex = lang == "en" ? 1 : 0;
        }
    }

    private void OnLanguageChanged14(object? sender, EventArgs e)
    {
        if (_closing || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;
        _ = Dispatcher.InvokeAsync(ApplyLanguage14);
    }

    private void LanguageSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_shellInitialized14 || _closing) return;
        if (LanguageSelector14?.SelectedItem is not ComboBoxItem item) return;
        string lang = NLLocalization.Normalize(item.Tag?.ToString());
        NLServiceNovoraSettings settings = _settingsService.Load();
        if (!string.Equals(settings.Language, lang, StringComparison.OrdinalIgnoreCase))
        {
            settings.Language = lang;
            _settingsService.Save(settings);
        }
        NLLocalization.SetLanguage(lang);
        ApplyLanguage14();
    }

    private void ApplyLanguage14()
    {
        if (NavHomeLabel14 is not null) NavHomeLabel14.Text = NLLocalization.T("INICIO", "HOME");
        if (NavIntegrationLabel14 is not null) NavIntegrationLabel14.Text = NLLocalization.T("FUNCIONES", "FEATURES");
        if (NavSettingsLabel14 is not null) NavSettingsLabel14.Text = NLLocalization.T("CONFIGURACION", "SETTINGS");

        if (SettingsVersionsEyebrow14 is not null) SettingsVersionsEyebrow14.Text = NLLocalization.T("VERSIONES", "VERSIONS");
        if (SettingsUpdatesTitle14 is not null) SettingsUpdatesTitle14.Text = NLLocalization.T("Actualizaciones", "Updates");
        if (CheckPcUpdateButton14 is not null) CheckPcUpdateButton14.Content = NLLocalization.T("Comprobar PC", "Check PC");
        if (CheckAndroidUpdateButton14 is not null) CheckAndroidUpdateButton14.Content = NLLocalization.T("Comprobar Android", "Check Android");
        if (SettingsOptimizeTitle14 is not null) SettingsOptimizeTitle14.Text = NLLocalization.T("Optimización segura del dispositivo", "Safe device optimization");
        if (DeviceFastPerformanceButton14 is not null && !_deviceFastPerformanceRunning)
            DeviceFastPerformanceButton14.Content = NLLocalization.T("OPTIMIZAR DISPOSITIVO", "OPTIMIZE DEVICE");
        if (SettingsLanguageLabel14 is not null) SettingsLanguageLabel14.Text = NLLocalization.T("IDIOMA / LANGUAGE", "LANGUAGE / IDIOMA");

        if (SettingsCompanionEyebrow14 is not null) SettingsCompanionEyebrow14.Text = NLLocalization.T("COMPANION", "COMPANION");
        if (SettingsCompanionTitle14 is not null) SettingsCompanionTitle14.Text = NLLocalization.T("App Android (LINK Control)", "Android App (LINK Control)");
        if (AndroidDownloadQrButton14 is not null) AndroidDownloadQrButton14.Content = NLLocalization.T("Mostrar QR", "Show QR");
        if (AndroidDownloadCopyButton14 is not null) AndroidDownloadCopyButton14.Content = NLLocalization.T("Copiar enlace", "Copy link");

        if (SettingsHelpEyebrow14 is not null) SettingsHelpEyebrow14.Text = NLLocalization.T("AYUDA", "HELP");
        if (SettingsHelpTitle14 is not null) SettingsHelpTitle14.Text = NLLocalization.T("Manuales y udev", "Manuals & udev");
        if (SettingsHelpCaption14 is not null) SettingsHelpCaption14.Text = NLLocalization.T("Guías USB/LAN y manual de usuario (Español / English).", "USB/LAN guides and user manual (Español / English).");

        UpdateDynamicModePill14();
    }

}
