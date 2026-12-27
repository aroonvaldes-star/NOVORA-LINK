using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NOVORA.ExInEngine;
using NOVORA.Model;
using NOVORA.Service;

namespace NOVORA;

/// <summary>
/// Modo Dinámico (Fase 3): vista compacta de control rápido, telemetría ligera cada 3 s
/// y 4 faders verticales ExIn sincronizados con GameInputPage14.
/// </summary>
public partial class NLUIWindowMain
{
    private const double DynamicWindowWidth14 = 840;
    private const double DynamicWindowHeight14 = 580;
    private const double DynamicWindowMinWidth14 = 780;
    private const double DynamicWindowMinHeight14 = 550;
    private static readonly TimeSpan DynamicSliderSaveDebounce14 = TimeSpan.FromMilliseconds(250);

    private bool _dynamicModeActive14;
    private bool _dynamicSlidersApplying14;
    private bool _dynamicMetricsRefreshing14;
    private bool _wasMaximizedBeforeDynamic14;
    private double _normalWidth14 = 1180;
    private double _normalHeight14 = 800;
    private double _normalMinWidth14 = 1000;
    private double _normalMinHeight14 = 610;
    private DispatcherTimer? _dynamicModeTimer14;
    private DispatcherTimer? _dynamicSliderSaveTimer14;
    private int? _pendingTriggerSens14;
    private int? _pendingStickSens14;
    private int? _pendingUiStickSens14;
    private int? _pendingUiMouseSens14;

    private void InitializeDynamicMode14()
    {
        if (_dynamicModeTimer14 is null)
        {
            _dynamicModeTimer14 = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _dynamicModeTimer14.Tick += DynamicModeTimer14_Tick;
            Closing += (_, _) => FlushPendingExInSensitivitySave14();
            Closed += (_, _) =>
            {
                _dynamicModeTimer14?.Stop();
                FlushPendingExInSensitivitySave14();
            };
        }

        if (_dynamicSliderSaveTimer14 is null)
        {
            _dynamicSliderSaveTimer14 = new DispatcherTimer
            {
                Interval = DynamicSliderSaveDebounce14
            };
            _dynamicSliderSaveTimer14.Tick += DynamicSliderSaveTimer14_Tick;
        }

        SyncDynamicSlidersFromSettings14();
        UpdateDynamicModePill14();
    }

    private void SyncDynamicSlidersFromSettings14()
    {
        NLServiceNovoraSettings settings = _settingsService.Load();
        int trigger = Math.Clamp(settings.ExInGameTriggerSensitivity, 25, 200);
        int stick = Math.Clamp(settings.ExInGameStickSensitivity, 25, 150);
        int uiStick = Math.Clamp(settings.ExInPointerSensitivity, 5, 40);
        int uiMouse = Math.Clamp(settings.ExInUiMouseSensitivity, 5, 40);

        _dynamicSlidersApplying14 = true;
        try
        {
            SetSliderAndLabel14(DynamicTriggerSensSlider14, DynamicTriggerSensText14, trigger);
            SetSliderAndLabel14(DynamicStickSensSlider14, DynamicStickSensText14, stick);
            SetSliderAndLabel14(DynamicUiStickSensSlider14, DynamicUiStickSensText14, uiStick);
            SetSliderAndLabel14(DynamicUiMouseSensSlider14, DynamicUiMouseSensText14, uiMouse);
        }
        finally
        {
            _dynamicSlidersApplying14 = false;
        }
    }

    private static void SetSliderAndLabel14(Slider? slider, TextBlock? label, double value)
    {
        if (slider is not null && Math.Abs(slider.Value - value) >= 0.5)
            slider.Value = value;
        if (label is not null)
            label.Text = $"{value:0}%";
    }

    private bool HasActiveDynamicEngine14() =>
        IsVisionEngineRunningVE() ||
        _linkEngineRuntimeLE?.IsRunningLE == true ||
        _androidLanDataGateway is not null ||
        _exInControlSession?.IsRunning == true;

    private void SyncDynamicModeState14()
    {
        if (_closing || !_shellInitialized14) return;

        if (_dynamicModeActive14)
        {
            UpdateDynamicPanelA14();
            UpdateDynamicLeDisplay14();
        }
    }

    private void DynamicModeToggle14_Click(object sender, RoutedEventArgs e)
    {
        SetDynamicMode14(!_dynamicModeActive14, manual: true);
    }

    private void SetDynamicMode14(bool active, bool manual)
    {
        if (_closing) return;

        if (_dynamicModeActive14 == active)
        {
            UpdateDynamicModePill14();
            return;
        }

        _dynamicModeActive14 = active;

        if (active)
        {
            double capturedWidth;
            double capturedHeight;
            if (WindowState == WindowState.Maximized)
            {
                _wasMaximizedBeforeDynamic14 = true;
                Rect restoreBounds = RestoreBounds;
                capturedWidth = !restoreBounds.IsEmpty && IsValidPositiveDimension14(restoreBounds.Width)
                    ? restoreBounds.Width
                    : (IsValidPositiveDimension14(Width) ? Width : ActualWidth);
                capturedHeight = !restoreBounds.IsEmpty && IsValidPositiveDimension14(restoreBounds.Height)
                    ? restoreBounds.Height
                    : (IsValidPositiveDimension14(Height) ? Height : ActualHeight);
                WindowState = WindowState.Normal;
            }
            else
            {
                _wasMaximizedBeforeDynamic14 = false;
                capturedWidth = IsValidPositiveDimension14(Width) ? Width : ActualWidth;
                capturedHeight = IsValidPositiveDimension14(Height) ? Height : ActualHeight;
            }

            _normalWidth14 = IsValidPositiveDimension14(capturedWidth) ? capturedWidth : 1180;
            _normalHeight14 = IsValidPositiveDimension14(capturedHeight) ? capturedHeight : 800;
            _normalMinWidth14 = IsValidPositiveDimension14(MinWidth) ? MinWidth : 1000;
            _normalMinHeight14 = IsValidPositiveDimension14(MinHeight) ? MinHeight : 610;

            MinWidth = DynamicWindowMinWidth14;
            MinHeight = DynamicWindowMinHeight14;
            Width = DynamicWindowWidth14;
            Height = DynamicWindowHeight14;

            TopNavigationBorder14.Visibility = Visibility.Collapsed;
            TopNavigationRow14.Height = new GridLength(0);
            HomeNormalContent14.Visibility = Visibility.Collapsed;
            DynamicModeRoot14.Visibility = Visibility.Visible;

            if (!string.Equals(_displayedPage14, "Home", StringComparison.OrdinalIgnoreCase))
                ShowPage14("Home");
            else
                UpdateNavigationState14("Home");

            _informationalPollingSuspended14 = true;
            UpdateDynamicPanelA14();
            UpdateDynamicLeDisplay14();
            _dynamicModeTimer14?.Start();
            _ = RefreshDynamicTelemetryOnce14Async();
        }
        else
        {
            _dynamicModeTimer14?.Stop();
            FlushPendingExInSensitivitySave14();
            _informationalPollingSuspended14 = false;

            DynamicModeRoot14.Visibility = Visibility.Collapsed;
            HomeNormalContent14.Visibility = Visibility.Visible;
            TopNavigationBorder14.Visibility = Visibility.Visible;
            TopNavigationRow14.Height = new GridLength(80);

            double restoredMinWidth = IsValidPositiveDimension14(_normalMinWidth14) ? _normalMinWidth14 : 1000;
            double restoredMinHeight = IsValidPositiveDimension14(_normalMinHeight14) ? _normalMinHeight14 : 610;
            double restoredWidth = Math.Max(IsValidPositiveDimension14(_normalWidth14) ? _normalWidth14 : 1180, restoredMinWidth);
            double restoredHeight = Math.Max(IsValidPositiveDimension14(_normalHeight14) ? _normalHeight14 : 800, restoredMinHeight);
            Width = restoredWidth;
            Height = restoredHeight;
            MinWidth = restoredMinWidth;
            MinHeight = restoredMinHeight;

            if (_wasMaximizedBeforeDynamic14)
            {
                _wasMaximizedBeforeDynamic14 = false;
                WindowState = WindowState.Maximized;
            }

            UpdateNavigationState14(_displayedPage14);
        }

        UpdateDynamicModePill14();
    }

    private static bool IsValidPositiveDimension14(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;

    private void UpdateDynamicModePill14()
    {
        if (DynamicModeToggle14 is null || DynamicModeLabel14 is null || DynamicModeDot14 is null)
            return;

        if (_dynamicModeActive14)
        {
            DynamicModeLabel14.Text = "MODO DINÁMICO";
            DynamicModeDot14.Fill = TryFindResource("GreenBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.LimeGreen;
            DynamicModeToggle14.SetResourceReference(BorderBrushProperty, "BlueBrush");
        }
        else
        {
            DynamicModeLabel14.Text = "NOVORA NORMAL";
            DynamicModeDot14.Fill = TryFindResource("MutedBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;
            DynamicModeToggle14.SetResourceReference(BorderBrushProperty, "BorderBrush");
        }
    }

    private void UpdateDynamicPanelA14()
    {
        if (DynamicConnPillText14 is null) return;

        bool lanAuthorized = _androidLanControl?.IsAuthorized == true || _androidLanDataGateway?.IsConnected == true;
        bool connected = _viewModel.Device.Connected || lanAuthorized;
        bool isLan = lanAuthorized || _viewModel.Device.IsWifiConnection;

        DynamicConnPillText14.Text = connected ? "CONECTADO" : "DESCONECTADO";
        DynamicConnDot14.Fill = connected
            ? TryFindResource("GreenBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.LimeGreen
            : TryFindResource("MutedBrush") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.Gray;

        string deviceName = !string.IsNullOrWhiteSpace(_viewModel.DeviceDisplayName) &&
                            !string.Equals(_viewModel.DeviceDisplayName, "Sin dispositivo", StringComparison.OrdinalIgnoreCase)
            ? _viewModel.DeviceDisplayName
            : _viewModel.Device.Serial;

        DynamicRouteDeviceText14.Text = connected
            ? $"{(isLan ? "LAN" : "USB")} - {(string.IsNullOrWhiteSpace(deviceName) ? "Android" : deviceName)}"
            : "Sin dispositivo";

        DynamicSwitchRouteButton14.Content = isLan ? "CAMBIAR A USB" : "CAMBIAR A LAN";
        DynamicSwitchRouteButton14.IsEnabled = !_closing && !_visionCommandApplyingVE && !ConnectionRouteBusy();

        bool veRunning = IsVisionEngineRunningVE();
        DynamicVeToggleButton14.Content = _pcVideoAuthorizationRequested
            ? "CANCELAR"
            : _visionCommandApplyingVE
                ? veRunning ? "DETENIENDO…" : "INICIANDO…"
                : veRunning ? "DETENER" : "INICIAR";
        DynamicVeToggleButton14.IsEnabled =
            (connected || veRunning || _pcVideoAuthorizationRequested) &&
            !_closing && !_visionCommandApplyingVE;

        DynamicDeactivateButton14.IsEnabled = !_closing && HasActiveDynamicEngine14();
        SyncDynamicExInModeButton14();
    }

    private void SyncDynamicExInModeButton14()
    {
        if (DynamicExInModeButton14 is null) return;
        bool hasGamepad = _exInEngine?.Status.ConnectedGamepads > 0 || _exInEngine?.LiveSnapshot?.Device is not null;
        ExInInputMode mode = _exInEngine?.Manager.ModeVE ?? ExInInputMode.Game;
        DynamicExInModeButton14.Content = mode == ExInInputMode.Ui ? "EXIN · UI" : "EXIN · JUEGO";
        DynamicExInModeButton14.IsEnabled = !_closing && hasGamepad && !_exInUiApplyingVE && !_androidControlApplying;
        DynamicExInModeButton14.SetResourceReference(BorderBrushProperty,
            hasGamepad ? "BlueBrush" : "BorderBrush");
    }

    private void SyncDynamicExInState14(ExInStatus status)
    {
        if (_exInEngine is null) return;

        bool available = (_exInEngine.LiveSnapshot?.Device is not null || status.ConnectedGamepads > 0) &&
                         !_exInUiApplyingVE && !_androidControlApplying;
        bool calibrating = _exInEngine.LiveSnapshot?.Calibrating == true;

        int trigger = (int)Math.Round(_exInEngine.Manager.GameTriggerSensitivityVE * 100d);
        int stick = (int)Math.Round(_exInEngine.Manager.GameStickSensitivityVE * 100d);
        int uiStick = (int)Math.Round(_exInEngine.Manager.PointerSensitivityVE * 100d);
        int uiMouse = (int)Math.Round(_exInEngine.Manager.UiMouseSensitivityVE * 100d);

        _dynamicSlidersApplying14 = true;
        try
        {
            SetSliderAndLabel14(DynamicTriggerSensSlider14, DynamicTriggerSensText14, trigger);
            SetSliderAndLabel14(DynamicStickSensSlider14, DynamicStickSensText14, stick);
            SetSliderAndLabel14(DynamicUiStickSensSlider14, DynamicUiStickSensText14, uiStick);
            SetSliderAndLabel14(DynamicUiMouseSensSlider14, DynamicUiMouseSensText14, uiMouse);
        }
        finally
        {
            _dynamicSlidersApplying14 = false;
        }

        if (DynamicTriggerSensSlider14 is not null) DynamicTriggerSensSlider14.IsEnabled = available && !calibrating;
        if (DynamicStickSensSlider14 is not null) DynamicStickSensSlider14.IsEnabled = available && !calibrating;
        if (DynamicUiStickSensSlider14 is not null) DynamicUiStickSensSlider14.IsEnabled = available && !calibrating;
        if (DynamicUiMouseSensSlider14 is not null) DynamicUiMouseSensSlider14.IsEnabled = available && !calibrating;

        SyncDynamicExInModeButton14();
    }

    private void UpdateDynamicLeDisplay14()
    {
        if (DynamicPanelALeUpText14 is null) return;

        var source = ActiveLinkSourceLE();
        if (source is { } active && _linkMeasurements.SessionKey is { } key)
        {
            _linkMeasurements.Observe(key, active.Relay.GetTrafficSnapshotLE(), DateTimeOffset.UtcNow);
        }

        string upText = _linkMeasurements.UploadMbps is double up ? $"{up:F2} Mb" : "--";
        string downText = _linkMeasurements.DownloadMbps is double down ? $"{down:F2} Mb" : "--";
        string relayText = _linkMeasurements.SessionKey is not null
            ? $"↑{_linkMeasurements.UploadedBytes / 1_000_000d:F1} ↓{_linkMeasurements.DownloadedBytes / 1_000_000d:F1} MB"
            : "Sin sesión";
        string tunnelText = _linkMeasurements.Tunnel is { } tunnel
            ? $"{tunnel.DownloadMbps:F1}↓ / {tunnel.LatencyMs:F0}ms"
            : source is not null ? activeStateText(source.Value.Transport) : "Sin medir";

        DynamicPanelALeUpText14.Text = upText;
        DynamicPanelALeDownText14.Text = downText;
        DynamicPanelALeRelayText14.Text = relayText;
        DynamicPanelALeTunnelText14.Text = tunnelText;

        DynamicPanelBLeStateText14.Text = source is not null
            ? $"Activa · {source.Value.Transport}"
            : _linkEngineRuntimeLE?.SessionLE is { } s ? s.State.ToString() : "Detenida";
        DynamicPanelBLeRelayText14.Text = relayText;
        DynamicPanelBLeRatesText14.Text = $"{upText} / {downText}";
        DynamicPanelBLeTunnelText14.Text = tunnelText;

        static string activeStateText(string transport) => $"Lista ({transport})";
    }

    private async void DynamicModeTimer14_Tick(object? sender, EventArgs e)
    {
        try
        {
            await RefreshDynamicTelemetryOnce14Async();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"NOVORA DynamicModeTimer14_Tick error: {ex}");
            if (!_closing)
                _viewModel.ConnectionStatus = "Modo Dinámico: " + ex.Message;
        }
    }

    private async Task RefreshDynamicTelemetryOnce14Async()
    {
        if (_closing || !_dynamicModeActive14 || WindowState == WindowState.Minimized || _dynamicMetricsRefreshing14)
            return;

        _dynamicMetricsRefreshing14 = true;
        try
        {
            SyncLinkMeasurementsLE();
            UpdateDynamicPanelA14();
            UpdateDynamicLeDisplay14();

            NLModelDeviceInfo device = _viewModel.Device;
            if (!device.Connected || string.IsNullOrWhiteSpace(device.Serial))
            {
                ResetDynamicMetricsDisplay14();
                return;
            }

            NLServiceDeviceMetricsSnapshot metrics = await _metricsService.GetAsync(device);
            if (!_closing && _dynamicModeActive14)
                ApplyDynamicMetricsDisplay14(metrics);
        }
        catch
        {
            if (!_closing && _dynamicModeActive14)
                ResetDynamicMetricsDisplay14();
        }
        finally
        {
            _dynamicMetricsRefreshing14 = false;
        }
    }

    private void ApplyDynamicMetricsDisplay14(NLServiceDeviceMetricsSnapshot metrics)
    {
        double cpu = Math.Clamp(metrics.CpuPercent, 0d, 100d);
        double ramPercent = metrics.TotalMemoryKb > 0
            ? Math.Clamp(metrics.UsedMemoryKb / (double)metrics.TotalMemoryKb * 100d, 0d, 100d)
            : 0d;
        int battery = Math.Clamp(metrics.BatteryPercent, 0, 100);
        double temp = Math.Max(0d, metrics.BatteryTemperatureC);
        double tempPercent = Math.Clamp(temp / 50d * 100d, 0d, 100d);

        DynamicBatteryProgress14.Value = battery;
        DynamicBatteryText14.Text = metrics.BatteryPercent > 0 ? $"{battery}% ⚡" : "--% ⚡";
        DynamicCpuText14.Text = metrics.CpuPercent > 0 ? $"{cpu:0.#}%" : "--";
        DynamicRamText14.Text = metrics.TotalMemoryKb > 0 ? $"{ramPercent:0.#}%" : "--";
        DynamicTempText14.Text = temp > 0 ? $"{temp:0.#}°C · {tempPercent:0}%" : "--";
    }

    private void ResetDynamicMetricsDisplay14()
    {
        if (DynamicBatteryProgress14 is null) return;
        DynamicBatteryProgress14.Value = 0;
        DynamicBatteryText14.Text = "--% ⚡";
        DynamicCpuText14.Text = "--";
        DynamicRamText14.Text = "--";
        DynamicTempText14.Text = "--";
    }

    private void DynamicSwitchRoute_Click(object sender, RoutedEventArgs e)
    {
        bool isLan = _androidLanControl?.IsAuthorized == true ||
                     _androidLanDataGateway?.IsConnected == true ||
                     _viewModel.Device.IsWifiConnection;
        if (isLan)
            HomeConnectionUsb_Click(sender, e);
        else
            HomeConnectionLan_Click(sender, e);
    }

    private async void DynamicVeToggle_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await ToggleVisionEngineVEAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"NOVORA DynamicVeToggle_Click error: {ex}");
            if (!_closing)
                ShowTopMessage14("VisionEngine: " + ex.Message, NLUIMessageKind14.Error);
        }
        finally
        {
            SyncDynamicModeState14();
        }
    }

    private async void DynamicDeactivate_Click(object sender, RoutedEventArgs e)
    {
        if (_closing) return;
        DynamicDeactivateButton14.IsEnabled = false;
        try
        {
            if (IsVisionEngineRunningVE())
                await SetVisionEngineRunningVEAsync(false);
            else if (_pcVideoAuthorizationRequested)
                ClearPcVideoAuthorizationRequest();

            await StopAndroidOwnedLinkAsync();
            if (_linkEngineRuntimeLE?.IsRunningLE == true)
                await _linkEngineRuntimeLE.StopAsync();

            if (_exInControlSession?.IsRunning == true)
                await _exInControlSession.StopAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"NOVORA DynamicDeactivate_Click error: {ex}");
            if (!_closing)
                ShowTopMessage14("No se pudieron detener todos los motores: " + ex.Message, NLUIMessageKind14.Error);
        }
        finally
        {
            UpdateRuntimeButtons();
            AndroidEngineStateChanged();
            SyncDynamicModeState14();
        }
    }

    private async void DynamicExInMode_Click(object sender, RoutedEventArgs e)
    {
        if (_closing || _exInEngine is null) return;
        try
        {
            ExInInputMode next = _exInEngine.Manager.ModeVE == ExInInputMode.Game
                ? ExInInputMode.Ui
                : ExInInputMode.Game;
            await SetExInModeFromUiVEAsync(next);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"NOVORA DynamicExInMode_Click error: {ex}");
            if (!_closing)
            {
                _viewModel.ConnectionStatus = "ExInEngine: " + ex.Message;
                ShowTopMessage14("ExInEngine: " + ex.Message, NLUIMessageKind14.Error);
            }
        }
        finally
        {
            SyncDynamicExInModeButton14();
        }
    }

    private void DynamicTriggerSens_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_dynamicSlidersApplying14 || !_shellInitialized14) return;
        int rounded = (int)Math.Round(e.NewValue);
        _exInEngine?.Manager.SetGameTriggerSensitivityVE(rounded / 100d);
        _pendingTriggerSens14 = rounded;
        ScheduleExInSensitivitySave14();
        if (DynamicTriggerSensText14 is not null)
            DynamicTriggerSensText14.Text = $"{rounded}%";
    }

    private void DynamicStickSens_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_dynamicSlidersApplying14 || !_shellInitialized14) return;
        int rounded = (int)Math.Round(e.NewValue);
        _exInEngine?.Manager.SetGameStickSensitivityVE(rounded / 100d);
        _pendingStickSens14 = rounded;
        ScheduleExInSensitivitySave14();
        if (DynamicStickSensText14 is not null)
            DynamicStickSensText14.Text = $"{rounded}%";

        if (ExInGameStickSensitivitySlider14 is not null &&
            Math.Abs(ExInGameStickSensitivitySlider14.Value - rounded) >= 0.5)
        {
            _dynamicSlidersApplying14 = true;
            try
            {
                ExInGameStickSensitivitySlider14.Value = rounded;
                ExInGameStickSensitivityText14.Text = $"{rounded}% · Juego";
            }
            finally { _dynamicSlidersApplying14 = false; }
        }
    }

    private void DynamicUiStickSens_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_dynamicSlidersApplying14 || !_shellInitialized14) return;
        int rounded = (int)Math.Round(e.NewValue);
        _exInEngine?.Manager.SetPointerSensitivityVE(rounded / 100d);
        _pendingUiStickSens14 = rounded;
        ScheduleExInSensitivitySave14();
        if (DynamicUiStickSensText14 is not null)
            DynamicUiStickSensText14.Text = $"{rounded}%";

        if (ExInPointerSensitivitySlider14 is not null &&
            Math.Abs(ExInPointerSensitivitySlider14.Value - rounded) >= 0.5)
        {
            _dynamicSlidersApplying14 = true;
            try
            {
                ExInPointerSensitivitySlider14.Value = rounded;
                ExInPointerSensitivityText14.Text = $"{rounded}% · UI";
            }
            finally { _dynamicSlidersApplying14 = false; }
        }
    }

    private void DynamicUiMouseSens_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_dynamicSlidersApplying14 || !_shellInitialized14) return;
        int rounded = (int)Math.Round(e.NewValue);
        _exInEngine?.Manager.SetUiMouseSensitivityVE(rounded / 100d);
        _pendingUiMouseSens14 = rounded;
        ScheduleExInSensitivitySave14();
        if (DynamicUiMouseSensText14 is not null)
            DynamicUiMouseSensText14.Text = $"{rounded}%";
    }

    private void ScheduleExInSensitivitySave14()
    {
        if (_dynamicSliderSaveTimer14 is null)
        {
            _dynamicSliderSaveTimer14 = new DispatcherTimer
            {
                Interval = DynamicSliderSaveDebounce14
            };
            _dynamicSliderSaveTimer14.Tick += DynamicSliderSaveTimer14_Tick;
        }

        _dynamicSliderSaveTimer14.Stop();
        _dynamicSliderSaveTimer14.Start();
    }

    private void DynamicSliderSaveTimer14_Tick(object? sender, EventArgs e)
    {
        FlushPendingExInSensitivitySave14();
    }

    private void FlushPendingExInSensitivitySave14()
    {
        _dynamicSliderSaveTimer14?.Stop();

        int? trigger = _pendingTriggerSens14;
        int? stick = _pendingStickSens14;
        int? uiStick = _pendingUiStickSens14;
        int? uiMouse = _pendingUiMouseSens14;

        if (trigger is null && stick is null && uiStick is null && uiMouse is null)
            return;

        _pendingTriggerSens14 = null;
        _pendingStickSens14 = null;
        _pendingUiStickSens14 = null;
        _pendingUiMouseSens14 = null;

        try
        {
            NLServiceNovoraSettings snapshot = _settingsService.Load();
            if (trigger is int t) snapshot.ExInGameTriggerSensitivity = t;
            if (stick is int s) snapshot.ExInGameStickSensitivity = s;
            if (uiStick is int us) snapshot.ExInPointerSensitivity = us;
            if (uiMouse is int um) snapshot.ExInUiMouseSensitivity = um;
            _settingsService.Save(snapshot);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"NOVORA FlushPendingExInSensitivitySave14 error: {ex}");
            if (!_closing)
                ShowTopMessage14("No se pudo guardar la sensibilidad ExIn: " + ex.Message, NLUIMessageKind14.Error);
        }
    }
}
