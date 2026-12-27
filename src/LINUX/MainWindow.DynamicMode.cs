using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NOVORA.ExInEngine;
using NOVORA.Linux.Control;
using System.Globalization;
using AvaloniaControl = Avalonia.Controls.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private const double DynamicWindowWidth = 840;
    private const double DynamicWindowHeight = 580;
    private const double DynamicWindowMinWidth = 780;
    private const double DynamicWindowMinHeight = 550;
    private const double BatteryBarTrackHeight = 136;

    private readonly Button _dynamicModeButton = new();
    private readonly TextBlock _dynamicModeLabel = new()
    {
        Text = "MODO DINÁMICO",
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly DispatcherTimer _dynamicTelemetryTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _dynamicSettingsSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private CancellationTokenSource? _dynamicMetricsCts;
    private bool _dynamicMetricsInFlight;
    private bool _dynamicSliderSettingsDirty;
    private bool _dynamicMode;
    private bool _syncingExInSliders;

    private double _normalWidth = 1180;
    private double _normalHeight = 800;
    private double _normalMinWidth = 1000;
    private double _normalMinHeight = 610;

    private AvaloniaControl? _homeNormalView;
    private AvaloniaControl? _homeDynamicView;

    // Panel A controls
    private readonly Border _dynConnDot = new()
    {
        Width = 8,
        Height = 8,
        CornerRadius = new CornerRadius(4),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _dynConnPillText = new() { Text = "DESCONECTADO", FontSize = 11, FontWeight = FontWeight.Bold };
    private readonly TextBlock _dynDeviceRouteText = new() { Text = "Sin dispositivo", FontSize = 15, FontWeight = FontWeight.Bold };
    private readonly Button _dynSwitchRouteButton = FlatButton("CAMBIAR A LAN");
    private readonly Button _dynVisionToggleButton = new() { Content = "INICIAR" };
    private readonly Button _dynDeactivateButton = FlatButton("DESACTIVAR");
    private readonly Button _dynExInModeButton = FlatButton("EXIN INACTIVO");
    private readonly TextBlock _dynPanelALeUp = new() { Text = "— Mbps", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynPanelALeDown = new() { Text = "— Mbps", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynPanelALeRelay = new() { Text = "— MB", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynPanelALeTunnel = new() { Text = "—", FontSize = 12, FontWeight = FontWeight.SemiBold };

    // Panel B controls
    private readonly Border _dynBatteryFill = new()
    {
        CornerRadius = new CornerRadius(6),
        VerticalAlignment = VerticalAlignment.Bottom,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Height = 0
    };
    private readonly TextBlock _dynBatteryText = new()
    {
        Text = "—%",
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _dynCpuText = new() { Text = "—%", FontSize = 14, FontWeight = FontWeight.Bold };
    private readonly TextBlock _dynRamText = new() { Text = "—%", FontSize = 14, FontWeight = FontWeight.Bold };
    private readonly TextBlock _dynTempText = new() { Text = "—°C · —%", FontSize = 14, FontWeight = FontWeight.Bold };
    private readonly TextBlock _dynLeStateText = new() { Text = "Detenida", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynLeRelayText = new() { Text = "— MB", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynLeRateText = new() { Text = "— / —", FontSize = 12, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _dynLeTunnelText = new() { Text = "—", FontSize = 12, FontWeight = FontWeight.SemiBold };

    private readonly Slider _dynTriggerSlider = CreateDynamicVerticalSlider(25, 200, 100);
    private readonly TextBlock _dynTriggerValText = new() { Text = "100%", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Slider _dynStickSlider = CreateDynamicVerticalSlider(25, 150, 85);
    private readonly TextBlock _dynStickValText = new() { Text = "85%", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Slider _dynPointerSlider = CreateDynamicVerticalSlider(5, 40, 20);
    private readonly TextBlock _dynPointerValText = new() { Text = "20%", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Slider _dynUiMouseSlider = CreateDynamicVerticalSlider(5, 40, 20);
    private readonly TextBlock _dynUiMouseValText = new() { Text = "20%", FontSize = 11, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center };

    private static Slider CreateDynamicVerticalSlider(double min, double max, double value) => new()
    {
        Orientation = Orientation.Vertical,
        Minimum = min,
        Maximum = max,
        Value = value,
        TickFrequency = 1,
        IsSnapToTickEnabled = true,
        Height = 76,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    private void InitializeDynamicMode()
    {
        _dynamicModeButton.Height = 32;
        _dynamicModeButton.Padding = new Thickness(12, 0);
        _dynamicModeButton.CornerRadius = new CornerRadius(16);
        _dynamicModeButton.BorderThickness = new Thickness(1.5);
        _dynamicModeButton.Margin = new Thickness(0, 0, 8, 0);
        _dynamicModeButton.Content = _dynamicModeLabel;
        _dynamicModeButton.Click += (_, _) => ToggleDynamicModeFromUser();

        _dynamicTelemetryTimer.Tick += (_, _) => OnDynamicTelemetryTick();
        _dynamicSettingsSaveTimer.Tick += (_, _) => FlushDynamicSliderSettingsSave();
        Closing += (_, _) => FlushDynamicSliderSettingsSave();
        Closed += (_, _) => StopDynamicModeTelemetry();

        _dynSwitchRouteButton.Click += (_, _) => SwitchRouteFromDynamicMode();
        _dynVisionToggleButton.Click += async (_, _) => await ToggleHomeVisionAsync();
        _dynDeactivateButton.Click += async (_, _) => await DeactivateAllEnginesAsync();
        _dynExInModeButton.Click += async (_, _) => await ToggleExInModeFromDynamicAsync();

        _dynTriggerSlider.ValueChanged += OnDynamicTriggerSliderChanged;
        _dynStickSlider.ValueChanged += OnDynamicStickSliderChanged;
        _dynPointerSlider.ValueChanged += OnDynamicPointerSliderChanged;
        _dynUiMouseSlider.ValueChanged += OnDynamicUiMouseSliderChanged;

        UpdateDynamicModePill();
    }

    private AvaloniaControl BuildDynamicModeView()
    {
        var container = new StackPanel
        {
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Panel A (top docked card)
        var panelAGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,14,Auto")
        };

        // Panel A - Left block
        var leftBlock = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var connPill = new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _dynConnDot, _dynConnPillText }
            }
        };
        _dynConnPillText.Foreground = Brush("TextBrush");
        _dynDeviceRouteText.Foreground = Brush("TextBrush");
        _dynDeviceRouteText.TextTrimming = TextTrimming.CharacterEllipsis;

        var leftButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _dynSwitchRouteButton.Height = 32;
        _dynSwitchRouteButton.Padding = new Thickness(10, 0);
        _dynSwitchRouteButton.FontSize = 11;
        StylePrimaryButton(_dynVisionToggleButton);
        _dynVisionToggleButton.Height = 32;
        _dynVisionToggleButton.MinWidth = 92;
        _dynVisionToggleButton.Padding = new Thickness(12, 0);
        _dynVisionToggleButton.FontSize = 11;
        leftButtons.Children.Add(_dynSwitchRouteButton);
        leftButtons.Children.Add(_dynVisionToggleButton);

        leftBlock.Children.Add(connPill);
        leftBlock.Children.Add(_dynDeviceRouteText);
        leftBlock.Children.Add(leftButtons);
        panelAGrid.Children.Add(leftBlock);

        // Panel A - Right block
        var rightBlock = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,12,Auto")
        };
        Grid.SetColumn(rightBlock, 2);

        var rightActionCol = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _dynDeactivateButton.Height = 32;
        _dynDeactivateButton.MinWidth = 134;
        _dynDeactivateButton.Padding = new Thickness(10, 0);
        _dynDeactivateButton.FontSize = 11;
        _dynExInModeButton.Height = 32;
        _dynExInModeButton.MinWidth = 134;
        _dynExInModeButton.Padding = new Thickness(10, 0);
        _dynExInModeButton.FontSize = 11;
        rightActionCol.Children.Add(_dynDeactivateButton);
        rightActionCol.Children.Add(_dynExInModeButton);
        rightBlock.Children.Add(rightActionCol);

        var leBox = new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 8),
            MinWidth = 220
        };
        Grid.SetColumn(leBox, 2);
        var leBoxStack = new StackPanel { Spacing = 6 };
        leBoxStack.Children.Add(Label("MEDICIONES · LE", "BlueBrush", 10, true));
        var leGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,10,*"),
            RowDefinitions = new RowDefinitions("Auto,6,Auto")
        };
        AddDynMetricCell(leGrid, 0, 0, "↑ Mb", _dynPanelALeUp);
        AddDynMetricCell(leGrid, 1, 0, "↓ Mb", _dynPanelALeDown);
        AddDynMetricCell(leGrid, 0, 1, "TRAFICO RELAY", _dynPanelALeRelay);
        AddDynMetricCell(leGrid, 1, 1, "Túnel ↔ AND", _dynPanelALeTunnel);
        leBoxStack.Children.Add(leGrid);
        leBox.Child = leBoxStack;
        rightBlock.Children.Add(leBox);

        panelAGrid.Children.Add(rightBlock);

        var panelACard = Card(panelAGrid);
        panelACard.Margin = new Thickness(0);
        panelACard.Padding = new Thickness(14, 12);
        container.Children.Add(panelACard);

        // Panel B (bottom docked card)
        var panelBGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,12,*")
        };

        // Left vertical battery bar
        var batteryPanel = new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        batteryPanel.Children.Add(Label("BAT", "MutedBrush", 10, true));
        var batteryTrack = new Border
        {
            Width = 26,
            Height = BatteryBarTrackHeight,
            CornerRadius = new CornerRadius(8),
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(2),
            Child = _dynBatteryFill
        };
        _dynBatteryFill.Background = Brush("GreenBrush");
        _dynBatteryText.Foreground = Brush("TextBrush");
        batteryPanel.Children.Add(batteryTrack);
        batteryPanel.Children.Add(_dynBatteryText);
        panelBGrid.Children.Add(batteryPanel);

        // Right side of Panel B (3 rows: Top 3 boxes, Middle 4 boxes, Bottom 4 vertical sliders)
        var rightBStack = new StackPanel { Spacing = 8 };
        Grid.SetColumn(rightBStack, 2);

        // Top row: CPU, RAM, % Temperatura
        var topMetrics = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        topMetrics.Children.Add(BuildDynBox("CPU", _dynCpuText, 0));
        topMetrics.Children.Add(BuildDynBox("RAM", _dynRamText, 2));
        topMetrics.Children.Add(BuildDynBox("% Temperatura", _dynTempText, 4));
        rightBStack.Children.Add(topMetrics);

        // Middle row: ESTADO LE, TRAFICO RELAY, Mb↑ / Mb↓, TUNEL ↔ ANDROID
        var midMetrics = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*,8,*") };
        midMetrics.Children.Add(BuildDynBox("ESTADO LE", _dynLeStateText, 0));
        midMetrics.Children.Add(BuildDynBox("TRAFICO RELAY", _dynLeRelayText, 2));
        midMetrics.Children.Add(BuildDynBox("Mb↑ / Mb↓", _dynLeRateText, 4));
        midMetrics.Children.Add(BuildDynBox("TUNEL ↔ ANDROID", _dynLeTunnelText, 6));
        rightBStack.Children.Add(midMetrics);

        // Bottom row: 4 vertical sliders
        var fadersGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*,8,*") };
        fadersGrid.Children.Add(BuildDynFaderBox("GAME · GATILLOS", _dynTriggerSlider, _dynTriggerValText, 0));
        fadersGrid.Children.Add(BuildDynFaderBox("GAME · JOYSTICKS", _dynStickSlider, _dynStickValText, 2));
        fadersGrid.Children.Add(BuildDynFaderBox("UI · JOYSTICKS", _dynPointerSlider, _dynPointerValText, 4));
        fadersGrid.Children.Add(BuildDynFaderBox("UI · MOUSE", _dynUiMouseSlider, _dynUiMouseValText, 6));
        rightBStack.Children.Add(fadersGrid);

        panelBGrid.Children.Add(rightBStack);

        var panelBCard = Card(panelBGrid);
        panelBCard.Margin = new Thickness(0);
        panelBCard.Padding = new Thickness(14, 12);
        container.Children.Add(panelBCard);

        SyncDynamicSlidersFromSettings();

        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = container
        };
    }

    private static void AddDynMetricCell(Grid grid, int colIndex, int rowIndex, string title, TextBlock valueText)
    {
        var stack = new StackPanel { Spacing = 1 };
        stack.Children.Add(Label(title, "MutedBrush", 10, true));
        valueText.Foreground = Brush("TextBrush");
        stack.Children.Add(valueText);
        Grid.SetColumn(stack, colIndex == 0 ? 0 : 2);
        Grid.SetRow(stack, rowIndex == 0 ? 0 : 2);
        grid.Children.Add(stack);
    }

    private static Border BuildDynBox(string title, TextBlock valueText, int column)
    {
        valueText.Foreground = Brush("TextBrush");
        valueText.TextTrimming = TextTrimming.CharacterEllipsis;
        var box = new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    Label(title, "MutedBrush", 9, true),
                    valueText
                }
            }
        };
        Grid.SetColumn(box, column);
        return box;
    }

    private static Border BuildDynFaderBox(string title, Slider slider, TextBlock valueText, int column)
    {
        valueText.Foreground = Brush("BlueBrush");
        var box = new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 6),
            Child = new StackPanel
            {
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = title,
                        FontSize = 9,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brush("MutedBrush"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    slider,
                    valueText
                }
            }
        };
        Grid.SetColumn(box, column);
        return box;
    }

    private bool IsAnyEngineActive() =>
        _host.HasVisionSession ||
        _host.VisionRequested ||
        _host.CurrentLinkEngine is { IsStarted: true } ||
        _host.CurrentLinkEngine is { IsConnected: true } ||
        _exInControlSession?.IsRunning == true;

    private void ToggleDynamicModeFromUser()
    {
        SetDynamicMode(!_dynamicMode);
    }

    private void UpdateDynamicModeState()
    {
        if (_shutdownStarted) return;

        RefreshDynamicPanelA();
    }

    private void SetDynamicMode(bool enable)
    {
        if (_dynamicMode == enable) return;
        _dynamicMode = enable;

        if (enable)
        {
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            _normalWidth = Width > DynamicWindowWidth ? Width : _normalWidth;
            _normalHeight = Height > DynamicWindowHeight ? Height : _normalHeight;
            _normalMinWidth = MinWidth > DynamicWindowMinWidth ? MinWidth : _normalMinWidth;
            _normalMinHeight = MinHeight > DynamicWindowMinHeight ? MinHeight : _normalMinHeight;

            MinWidth = DynamicWindowMinWidth;
            MinHeight = DynamicWindowMinHeight;
            Width = DynamicWindowWidth;
            Height = DynamicWindowHeight;

            if (_navigationBorder is not null) _navigationBorder.IsVisible = false;
            if (_shellGrid is not null) _shellGrid.RowDefinitions[1].Height = new GridLength(0);

            foreach (Button button in _navigation.Children.OfType<Button>())
            {
                bool isHome = Equals(button.Tag, "Inicio");
                button.IsEnabled = isHome;
                button.Opacity = isHome ? 1.0 : 0.4;
            }
            ShowPage("Inicio");

            if (_homeNormalView is not null) _homeNormalView.IsVisible = false;
            if (_homeDynamicView is not null) _homeDynamicView.IsVisible = true;

            _linkSessionTimer.Stop();
            _dynamicTelemetryTimer.Start();
            RefreshDynamicPanelA();
            OnDynamicTelemetryTick();
        }
        else
        {
            StopDynamicModeTelemetry();
            if (!_shutdownStarted)
                _linkSessionTimer.Start();

            MinWidth = _normalMinWidth;
            MinHeight = _normalMinHeight;
            Width = _normalWidth;
            Height = _normalHeight;

            if (_navigationBorder is not null) _navigationBorder.IsVisible = true;
            if (_shellGrid is not null) _shellGrid.RowDefinitions[1].Height = new GridLength(80);

            foreach (Button button in _navigation.Children.OfType<Button>())
            {
                button.IsEnabled = true;
                button.Opacity = 1.0;
            }

            if (_homeDynamicView is not null) _homeDynamicView.IsVisible = false;
            if (_homeNormalView is not null) _homeNormalView.IsVisible = true;
        }

        UpdateDynamicModePill();
    }

    private void StopDynamicModeTelemetry()
    {
        _dynamicTelemetryTimer.Stop();
        FlushDynamicSliderSettingsSave();
        CancellationTokenSource? cts = Interlocked.Exchange(ref _dynamicMetricsCts, null);
        try { cts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private void UpdateDynamicModePill()
    {
        if (_dynamicMode)
        {
            _dynamicModeLabel.Text = "NOVORA NORMAL";
            _dynamicModeLabel.Foreground = Brush("#FFFFFF");
            _dynamicModeButton.Background = Brush("BlueBrush");
            _dynamicModeButton.BorderBrush = Brush("BlueBrush");
        }
        else
        {
            _dynamicModeLabel.Text = "MODO DINÁMICO";
            _dynamicModeLabel.Foreground = Brush("TextBrush");
            _dynamicModeButton.Background = Brush("PanelBrush2");
            _dynamicModeButton.BorderBrush = Brush("BorderBrush");
        }
    }

    private void RefreshDynamicPanelA()
    {
        string? route = _host.SelectedTransport;
        bool authorized = route == "USB" ? _host.IsUsbAuthorized : route == "LAN" && _host.IsLanAuthorized;
        _dynConnPillText.Text = authorized ? "CONECTADO" : "DESCONECTADO";
        _dynConnDot.Background = Brush(authorized ? "GreenBrush" : "MutedBrush");

        string deviceName = authorized
            ? route == "USB"
                ? _adbDevices.ItemsSource?.OfType<AdbDevice>().FirstOrDefault(d => d.Serial == _host.UsbSerial)?.Model ?? _host.UsbSerial ?? "Android"
                : "Android"
            : "Sin dispositivo";
        _dynDeviceRouteText.Text = authorized ? $"{route} · {deviceName}" : "Sin dispositivo";

        string nextRoute = route == "LAN" ? "USB" : "LAN";
        _dynSwitchRouteButton.Content = $"CAMBIAR A {nextRoute}";

        bool capturing = _host.HasVisionSession || _host.VisionRequested;
        _dynVisionToggleButton.Content = capturing ? "DETENER" : "INICIAR";

        _dynDeactivateButton.IsEnabled = IsAnyEngineActive();
        UpdateDynamicModeExInStatus();
    }

    private void UpdateDynamicModeExInStatus()
    {
        bool exInRunning = _exInControlSession?.IsRunning == true;
        ExInInputMode mode = _exInEngine?.Manager.ModeVE ?? ExInInputMode.Game;
        if (!exInRunning && _exInEngine?.LiveSnapshot?.Device is null)
        {
            _dynExInModeButton.Content = "EXIN INACTIVO";
            _dynExInModeButton.IsEnabled = false;
            return;
        }
        _dynExInModeButton.IsEnabled = !_exInUiApplyingVE && !_exInRemoteApplyingVE;
        _dynExInModeButton.Content = mode == ExInInputMode.Ui ? "EXIN ACTIVO · UI" : "EXIN ACTIVO · JUEGO";
    }

    private void UpdateDynamicModeLinkMetrics(
        ILinuxLinkEngine? engine,
        LinuxLinkMeasurements measurements,
        (string State, string Link, string Recovery) presentation)
    {
        _dynLeStateText.Text = presentation.State;

        if (measurements.UploadMbps is double up && measurements.DownloadMbps is double down)
        {
            _dynPanelALeUp.Text = $"{up:F1} Mbps";
            _dynPanelALeDown.Text = $"{down:F1} Mbps";
            _dynLeRateText.Text = $"↑{up:F1} / ↓{down:F1}";
            double totalMb = (measurements.UploadedBytes + measurements.DownloadedBytes) / 1_000_000d;
            string relayStr = $"{totalMb:F2} MB";
            _dynPanelALeRelay.Text = relayStr;
            _dynLeRelayText.Text = $"↓{measurements.DownloadedBytes / 1_000_000d:F1} ↑{measurements.UploadedBytes / 1_000_000d:F1} MB";
        }
        else if (engine?.TrafficSnapshot is { } snap)
        {
            _dynPanelALeUp.Text = "0.0 Mbps";
            _dynPanelALeDown.Text = "0.0 Mbps";
            _dynLeRateText.Text = "Observando…";
            double totalMb = (snap.TxBytes + snap.RxBytes) / 1_000_000d;
            _dynPanelALeRelay.Text = $"{totalMb:F2} MB";
            _dynLeRelayText.Text = $"↓{snap.RxBytes / 1_000_000d:F1} ↑{snap.TxBytes / 1_000_000d:F1} MB";
        }
        else
        {
            _dynPanelALeUp.Text = "— Mbps";
            _dynPanelALeDown.Text = "— Mbps";
            _dynPanelALeRelay.Text = "— MB";
            _dynLeRateText.Text = "— / —";
            _dynLeRelayText.Text = "— MB";
        }

        if (measurements.TunnelResult is { } tunnel)
        {
            string tunnelText = $"↓{tunnel.DownloadMbps:F0} ↑{tunnel.UploadMbps:F0} · {tunnel.LatencyMs:F0}ms";
            _dynPanelALeTunnel.Text = tunnelText;
            _dynLeTunnelText.Text = tunnelText;
        }
        else
        {
            string fallback = engine?.IsConnected == true ? "Conectado" : "—";
            _dynPanelALeTunnel.Text = fallback;
            _dynLeTunnelText.Text = fallback;
        }
    }

    private void SwitchRouteFromDynamicMode()
    {
        string targetRoute = _host.SelectedTransport == "LAN" ? "USB" : "LAN";
        bool targetAuthorized = targetRoute == "USB" ? _host.IsUsbAuthorized : _host.IsLanAuthorized;
        _host.SelectTransport(targetRoute);
        _linkRouteSelector.SelectedIndex = targetRoute == "LAN" ? 2 : 1;
        if (targetAuthorized)
        {
            UpdateDeviceStatus();
            SetMessage($"Ruta cambiada a {targetRoute}.");
        }
        else
        {
            _ = OpenConnectionSetupAsync(targetRoute);
        }
    }

    private async Task DeactivateAllEnginesAsync()
    {
        _dynDeactivateButton.IsEnabled = false;
        try
        {
            if (_host.HasVisionSession || _host.VisionRequested)
                await _host.StopVisionAsync();
            await _host.StopLinkAsync();
            if (_exInControlSession is { IsRunning: true })
                await _exInControlSession.StopAsync();
            SetMessage("Motores detenidos.");
        }
        catch (Exception ex)
        {
            SetMessage($"No se pudieron detener todos los motores: {ex.Message}", "#f87171");
        }
        finally
        {
            UpdateVisionState();
            UpdateDeviceStatus();
            ApplyLinkSessionVE();
            UpdateDynamicModeState();
        }
    }

    private async Task ToggleExInModeFromDynamicAsync()
    {
        if (_exInEngine is null) return;
        ExInInputMode next = _exInEngine.Manager.ModeVE == ExInInputMode.Ui
            ? ExInInputMode.Game
            : ExInInputMode.Ui;
        await SetExInModeFromUiVEAsync(next);
        UpdateDynamicModeExInStatus();
    }

    private void OnDynamicTelemetryTick()
    {
        if (!_dynamicMode || _shutdownStarted) return;
        if (_host.CurrentLinkEngine is { IsConnected: true } liveEngine)
            _host.LinkMeasurements.ObserveTraffic(liveEngine);
        ApplyLinkSessionVE();
        _ = RefreshDynamicDeviceMetricsAsync();
    }

    private string? ResolveDynamicMetricsSerial()
    {
        if (!string.IsNullOrWhiteSpace(_host.UsbSerial))
            return _host.UsbSerial;
        if (!string.IsNullOrWhiteSpace(_exInControlSession?.Serial))
            return _exInControlSession.Serial;
        return _adbDevices.ItemsSource?.OfType<AdbDevice>().FirstOrDefault()?.Serial;
    }

    private async Task RefreshDynamicDeviceMetricsAsync()
    {
        if (_dynamicMetricsInFlight || !_dynamicMode || _shutdownStarted) return;
        string? serial = ResolveDynamicMetricsSerial();
        if (string.IsNullOrWhiteSpace(serial))
        {
            ApplyDynamicDeviceMetrics(null);
            return;
        }

        _dynamicMetricsInFlight = true;
        CancellationTokenSource? previous = Interlocked.Exchange(ref _dynamicMetricsCts, null);
        try { previous?.Cancel(); }
        catch (ObjectDisposedException) { }
        var cts = new CancellationTokenSource();
        _dynamicMetricsCts = cts;
        try
        {
            LinuxDeviceMetricsSnapshot? snapshot = await LinuxDeviceMetrics.TryGetAsync(_host.Adb, serial, cts.Token);
            if (!cts.IsCancellationRequested && _dynamicMode && !_shutdownStarted)
                Dispatcher.UIThread.Post(() => ApplyDynamicDeviceMetrics(snapshot));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            if (!cts.IsCancellationRequested && _dynamicMode && !_shutdownStarted)
                Dispatcher.UIThread.Post(() => ApplyDynamicDeviceMetrics(null));
        }
        finally
        {
            Interlocked.CompareExchange(ref _dynamicMetricsCts, null, cts);
            cts.Dispose();
            _dynamicMetricsInFlight = false;
        }
    }

    private void ApplyDynamicDeviceMetrics(LinuxDeviceMetricsSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            _dynCpuText.Text = "—%";
            _dynRamText.Text = "—%";
            _dynTempText.Text = "—°C · —%";
            _dynBatteryText.Text = "—%";
            _dynBatteryFill.Height = 0;
            return;
        }

        _dynCpuText.Text = string.Create(CultureInfo.InvariantCulture, $"{snapshot.CpuPercent:F0}%");
        _dynRamText.Text = string.Create(CultureInfo.InvariantCulture, $"{snapshot.RamPercent:F0}%");
        _dynTempText.Text = string.Create(CultureInfo.InvariantCulture, $"{snapshot.TemperatureC:F1}°C · {snapshot.TemperaturePercent}%");

        int bat = Math.Clamp(snapshot.BatteryPercent, 0, 100);
        _dynBatteryText.Text = snapshot.IsCharging ? $"{bat}% ⚡" : $"{bat}%";
        _dynBatteryFill.Height = Math.Max(4, BatteryBarTrackHeight * bat / 100.0);
        _dynBatteryFill.Background = Brush(bat <= 20 ? "#f87171" : bat <= 40 ? "#fbbf24" : "GreenBrush");
    }

    private void SyncDynamicSlidersFromSettings()
    {
        _syncingExInSliders = true;
        try
        {
            _dynTriggerSlider.Value = Math.Clamp(_exInSettings.GameTriggerSensitivity, 25, 200);
            _dynTriggerValText.Text = $"{_dynTriggerSlider.Value:0}%";
            _dynStickSlider.Value = Math.Clamp(_exInSettings.GameStickSensitivity, 25, 150);
            _dynStickValText.Text = $"{_dynStickSlider.Value:0}%";
            _dynPointerSlider.Value = Math.Clamp(_exInSettings.PointerSensitivity, 5, 40);
            _dynPointerValText.Text = $"{_dynPointerSlider.Value:0}%";
            _dynUiMouseSlider.Value = Math.Clamp(_exInSettings.UiMouseSensitivity, 5, 40);
            _dynUiMouseValText.Text = $"{_dynUiMouseSlider.Value:0}%";
        }
        finally
        {
            _syncingExInSliders = false;
        }
    }

    private void QueueDynamicSliderSettingsSave(ExIn.LinuxExInSettings settings)
    {
        if (settings == _exInSettings) return;
        _exInSettings = settings;
        _dynamicSliderSettingsDirty = true;
        _dynamicSettingsSaveTimer.Stop();
        _dynamicSettingsSaveTimer.Start();
    }

    private void FlushDynamicSliderSettingsSave()
    {
        _dynamicSettingsSaveTimer.Stop();
        if (!_dynamicSliderSettingsDirty) return;
        _dynamicSliderSettingsDirty = false;
        try { _exInSettings.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_shutdownStarted && !_exInClosing)
                SetMessage($"ExInEngine: no se pudo guardar su configuración: {ex.Message}", "#f87171");
        }
    }

    private void OnDynamicTriggerSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        _dynTriggerValText.Text = $"{e.NewValue:0}%";
        if (_syncingExInSliders) return;
        _syncingExInSliders = true;
        try
        {
            _exInEngine?.Manager.SetGameTriggerSensitivityVE(e.NewValue / 100d);
            QueueDynamicSliderSettingsSave(_exInSettings with { GameTriggerSensitivity = (int)Math.Round(e.NewValue) });
            _exInGameTriggerSensitivitySlider.Value = e.NewValue;
            _exInGameTriggerSensitivityText.Text = $"{e.NewValue:0}% · Gatillos";
        }
        finally { _syncingExInSliders = false; }
    }

    private void OnDynamicStickSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        _dynStickValText.Text = $"{e.NewValue:0}%";
        if (_syncingExInSliders) return;
        _syncingExInSliders = true;
        try
        {
            _exInEngine?.Manager.SetGameStickSensitivityVE(e.NewValue / 100d);
            QueueDynamicSliderSettingsSave(_exInSettings with { GameStickSensitivity = (int)Math.Round(e.NewValue) });
            _exInGameStickSensitivitySlider.Value = e.NewValue;
            _exInGameStickSensitivityText.Text = $"{e.NewValue:0}% · Juego";
        }
        finally { _syncingExInSliders = false; }
    }

    private void OnDynamicPointerSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        _dynPointerValText.Text = $"{e.NewValue:0}%";
        if (_syncingExInSliders) return;
        _syncingExInSliders = true;
        try
        {
            _exInEngine?.Manager.SetPointerSensitivityVE(e.NewValue / 100d);
            QueueDynamicSliderSettingsSave(_exInSettings with { PointerSensitivity = (int)Math.Round(e.NewValue) });
            _exInPointerSensitivitySlider.Value = e.NewValue;
            _exInPointerSensitivityText.Text = $"{e.NewValue:0}% · UI";
        }
        finally { _syncingExInSliders = false; }
    }

    private void OnDynamicUiMouseSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        _dynUiMouseValText.Text = $"{e.NewValue:0}%";
        if (_syncingExInSliders) return;
        _syncingExInSliders = true;
        try
        {
            _exInEngine?.Manager.SetUiMouseSensitivityVE(e.NewValue / 100d);
            QueueDynamicSliderSettingsSave(_exInSettings with { UiMouseSensitivity = (int)Math.Round(e.NewValue) });
        }
        finally { _syncingExInSliders = false; }
    }
}
