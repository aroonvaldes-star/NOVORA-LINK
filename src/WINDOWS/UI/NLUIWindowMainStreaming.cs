using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NOVORA.Control;
using NOVORA.Streaming;
using NOVORA.VisionEngine.Core;
using NOVORA.VisionEngine.Video;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace NOVORA;

// Streaming page (LIVE / REC): RTMP (ffmpeg) or OBS WebSocket + integrated monitor & live chat.
public partial class NLUIWindowMain
{
    private readonly NLStreamingService _streaming14 = new();
    private readonly NLStreamSettingsStore _streamSettingsStore14 = new();
    private NLStreamSettings _streamSettings14 = new();
    private readonly object _streamVeHookGate14 = new();
    private readonly object _streamVeFrameGate14 = new();
    private volatile VECoreEngine? _streamHookedVeEngine14;
    private volatile VEVideoManager? _streamHookedVeVideo14;
    private byte[]? _streamVeRgba14;
    private int _streamVeWidth14;
    private int _streamVeHeight14;
    private long _streamVeSeq14;
    private IReadOnlyList<NLStreamVideoSourceOption> _streamDiscoveredSources14 = Array.Empty<NLStreamVideoSourceOption>();
    private IReadOnlyList<NLStreamAudioSourceOption> _streamDiscoveredAudio14 = Array.Empty<NLStreamAudioSourceOption>();
    private readonly Dictionary<NLStreamVideoSource, string> _streamLastSourceInputs14 = new();
    private readonly Dictionary<NLStreamVideoSource, string> _streamLastSourceLabels14 = new();
    private NLStreamVideoSource _streamCurrentVideoSource14 = NLStreamVideoSource.VisionEngine;
    private const string StreamSavedFallbackTag14 = " [guardada · no detectada]";
    private bool _syncingStreamVideoSource14;
    private bool _syncingStreamAudio14;
    private string _streamSelectedAudioDevice14 = "";
    private string _streamSelectedMicDevice14 = NLStreamingService.WindowsMicDefaultDevice;
    private bool _syncingStreamProfile14;
    private IReadOnlyList<NLStreamProfile> _streamProfiles14 = Array.Empty<NLStreamProfile>();
    private bool _streamActionBusy14;
    private bool _streamRecBusy14;
    private string _streamPreviewMode14 = "AUTO";
    private bool _streamPreviewMuted14;
    private bool _streamPreviewPortrait14;
    private string _streamChatFilter14 = "Todos";
    private readonly List<(string Plat, WpfColor BadgeColor, string User, string Time, string Text)> _streamChatItems14 = new();

    private const int StreamPreviewMaxWidth14 = 640;
    private const int StreamPreviewMaxHeight14 = 360;
    private const int StreamDevicePreviewWidth14 = 640;
    private const int StreamDevicePreviewHeight14 = 360;

    private DispatcherTimer? _streamPreviewTimer14;
    private WriteableBitmap? _streamPreviewBitmap14;
    private int _streamPreviewBitmapWidth14;
    private int _streamPreviewBitmapHeight14;
    private byte[]? _streamPreviewVeRgba14;
    private byte[]? _streamPreviewBgra14;
    private byte[]? _streamPreviewGdiScratch14;
    private long _streamPreviewVeSeq14;
    private long _streamPreviewGeneration14;
    private int _streamPreviewCaptureBusy14;
    private bool _streamPreviewActive14;
    private bool _streamPreviewHasFrame14;

    private readonly object _streamDevicePreviewGate14 = new();
    private Process? _streamDevicePreviewProc14;
    private CancellationTokenSource? _streamDevicePreviewCts14;
    private string? _streamDevicePreviewKey14;
    private DateTimeOffset _streamDevicePreviewRetryAfterUtc14 = DateTimeOffset.MinValue;
    private byte[]? _streamDevicePreviewFrame14;
    private long _streamDevicePreviewSeq14;
    private long _streamDevicePreviewRenderedSeq14;

    private void InitializeStreaming14()
    {
        _streaming14.SetVisionEngineFrameProvider(TryGetWindowsVisionStreamFrame14);
        _streaming14.SetAudioSessionFactory(CreateWindowsStreamAudioSession14);
        _streaming14.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closing) return;
            ShowTopMessage14("Streaming: " + message);
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            UpdateStreamingState14();
        }));
        _streaming14.MonitorChanged += sample => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closing) return;
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            else
                AttachWindowsVisionFrameHook14();
            UpdateStreamingMonitor14(sample);
            UpdateStreamingState14();
        }));
        _streaming14.RecordingChanged += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_closing) return;
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            UpdateStreamingPreview14();
        }));

        if (StreamingPage14 is not null)
            StreamingPage14.IsVisibleChanged += OnStreamingPageIsVisibleChanged14;
        Closing += OnWindowClosingStopStreamPreview14;
        Closed += OnWindowClosedStopStreamPreview14;

        _ = RefreshDiscoveredVideoSourcesAsync14(announce: false);
        RefreshDiscoveredAudioSources14(announce: false);
        LoadStreamingSettings14();
        UpdateStreamingPanels14();
        UpdateStreamingState14();
        RenderStreamChat14();

        if (StreamingPage14?.IsVisible == true)
            StartStreamingPreview14();
    }

    private INLStreamAudioSession? CreateWindowsStreamAudioSession14(
        NLStreamSettings settings,
        string deviceId,
        bool isMicrophone) =>
        NLWindowsAudioCapture.CreateSession(
            settings,
            deviceId,
            isMicrophone,
            () => _visionEngineVE?.RuntimeVE?.AudioVE,
            warning => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_closing)
                    ShowTopMessage14("Streaming (audio): " + warning, NLUIMessageKind14.Warning);
            })));

    private void LoadStreamingSettings14()
    {
        if (!_streamSettingsStore14.Exists)
        {
            _streamSettings14 = _streamSettings14 with { AudioEnabled = true };
            ApplyStreamingAudioToUi14(_streamSettings14);
            RefreshStreamProfiles14(Array.Empty<NLStreamProfile>(), "");
            return;
        }
        try
        {
            NLStreamSettingsCatalog catalog = _streamSettingsStore14.LoadCatalog();
            NLStreamSettings active = catalog.Active;
            // Migrar una sola vez configuraciones guardadas en Windows antes de existir controles de audio en LIVE/REC.
            if (!catalog.AudioConfigured &&
                !active.AudioEnabled &&
                !active.MicrophoneEnabled &&
                string.IsNullOrWhiteSpace(active.AudioDevice) &&
                string.IsNullOrWhiteSpace(active.MicrophoneDevice))
            {
                active = active with { AudioEnabled = true };
            }
            ApplyStreamingSettingsToUi14(active);
            RefreshStreamProfiles14(catalog.Profiles, catalog.ActiveProfileName);
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: no se pudo cargar la configuración guardada: " + ex.Message, NLUIMessageKind14.Warning);
        }
    }

    private void ApplyStreamingSettingsToUi14(NLStreamSettings saved)
    {
        _streamSettings14 = saved;
        _streamLastSourceInputs14[saved.VideoSource] = saved.VideoSourceInput;
        if (!string.IsNullOrWhiteSpace(saved.VideoSourceLabel))
            _streamLastSourceLabels14[saved.VideoSource] = StripSavedFallbackTag14(saved.VideoSourceLabel);
        _streamCurrentVideoSource14 = saved.VideoSource;

        _syncingStreamVideoSource14 = true;
        try
        {
            if (StreamModeSelector14 is not null)
                StreamModeSelector14.SelectedIndex = saved.Mode == NLStreamMode.ObsWebSocket ? 1 : 0;
            if (StreamVideoSourceSelector14 is not null)
                StreamVideoSourceSelector14.SelectedIndex = saved.VideoSource switch
                {
                    NLStreamVideoSource.VisionEngine => 0,
                    NLStreamVideoSource.Desktop => 1,
                    NLStreamVideoSource.Window => 2,
                    NLStreamVideoSource.Camera => 3,
                    NLStreamVideoSource.Custom => 4,
                    _ => 0
                };
            if (StreamRtmpUrl14 is not null) StreamRtmpUrl14.Text = saved.RtmpUrl;
            if (StreamRtmpKey14 is not null) StreamRtmpKey14.Password = saved.RtmpKey;
            if (StreamBitrate14 is not null) StreamBitrate14.Text = saved.BitrateKbps.ToString(CultureInfo.InvariantCulture);
            if (StreamFps14 is not null) StreamFps14.Text = saved.Fps.ToString(CultureInfo.InvariantCulture);
            if (StreamObsHost14 is not null) StreamObsHost14.Text = saved.ObsHost;
            if (StreamObsPort14 is not null) StreamObsPort14.Text = saved.ObsPort.ToString(CultureInfo.InvariantCulture);
            if (StreamObsPassword14 is not null) StreamObsPassword14.Password = saved.ObsPassword;
            if (StreamVideoSourceInput14 is not null) StreamVideoSourceInput14.Text = saved.VideoSourceInput;
        }
        finally
        {
            _syncingStreamVideoSource14 = false;
        }
        PopulateVideoSourceControls14();
        ApplyStreamingAudioToUi14(saved);
        UpdateStreamingPanels14();
    }

    private void ApplyStreamingAudioToUi14(NLStreamSettings saved)
    {
        _streamSelectedAudioDevice14 = saved.AudioDevice?.Trim() ?? "";
        _streamSelectedMicDevice14 = string.IsNullOrWhiteSpace(saved.MicrophoneDevice)
            ? NLStreamingService.WindowsMicDefaultDevice
            : saved.MicrophoneDevice.Trim();

        _syncingStreamAudio14 = true;
        try
        {
            if (StreamAudioEnabled14 is not null)
                StreamAudioEnabled14.IsChecked = saved.AudioEnabled;
            if (StreamMicEnabled14 is not null)
                StreamMicEnabled14.IsChecked = saved.MicrophoneEnabled;
        }
        finally
        {
            _syncingStreamAudio14 = false;
        }
        PopulateAudioSourceControls14();
    }

    private void StreamRefreshAudioButton14_Click(object sender, RoutedEventArgs e) =>
        RefreshDiscoveredAudioSources14(announce: true);

    private void RefreshDiscoveredAudioSources14(bool announce)
    {
        bool veAudioActive = _visionEngineVE?.RuntimeVE?.AudioVE?.StatusVE.State == NOVORA.VisionEngine.Audio.VEAudioStates.Streaming;
        _streamDiscoveredAudio14 = NLWindowsAudioCapture.DiscoverAudioSources(veAudioActive);
        PopulateAudioSourceControls14();
        if (announce)
        {
            int outputs = _streamDiscoveredAudio14.Count(a => a.IsMonitor);
            int mics = _streamDiscoveredAudio14.Count(a => !a.IsMonitor);
            ShowTopMessage14($"Audio actualizado: {outputs} fuente(s) de salida y {mics} micrófono(s).");
        }
    }

    private void PopulateAudioSourceControls14()
    {
        if (StreamAudioOutputSelector14 is null || StreamAudioInputSelector14 is null)
            return;

        var outputs = _streamDiscoveredAudio14.Where(a => a.IsMonitor).ToList();
        if (outputs.Count == 0)
        {
            outputs.Add(new NLStreamAudioSourceOption(
                "",
                "Automático (Teléfono en VisionEngine / Audio del PC)",
                "Selección inteligente de audio",
                IsMonitor: true,
                IsRunning: true,
                IsDefaultSinkMonitor: true));
        }

        var inputs = _streamDiscoveredAudio14.Where(a => !a.IsMonitor).ToList();
        if (inputs.Count == 0)
        {
            inputs.Add(new NLStreamAudioSourceOption(
                NLStreamingService.WindowsMicDefaultDevice,
                "Micrófono predeterminado de Windows",
                "WASAPI · entrada predeterminada",
                IsMonitor: false,
                IsRunning: true));
        }

        int outIdx = ResolveAudioListIndex14(outputs, _streamSelectedAudioDevice14);
        int inIdx = ResolveAudioListIndex14(inputs, _streamSelectedMicDevice14);

        _syncingStreamAudio14 = true;
        try
        {
            StreamAudioOutputSelector14.ItemsSource = outputs;
            StreamAudioOutputSelector14.SelectedIndex = outIdx;
            if (outIdx >= 0 && outIdx < outputs.Count)
                _streamSelectedAudioDevice14 = outputs[outIdx].DeviceId;

            StreamAudioInputSelector14.ItemsSource = inputs;
            StreamAudioInputSelector14.SelectedIndex = inIdx;
            if (inIdx >= 0 && inIdx < inputs.Count)
                _streamSelectedMicDevice14 = inputs[inIdx].DeviceId;
        }
        finally
        {
            _syncingStreamAudio14 = false;
        }

        UpdateAudioControlsState14();
    }

    private static int ResolveAudioListIndex14(List<NLStreamAudioSourceOption> list, string desiredDeviceId)
    {
        string clean = desiredDeviceId?.Trim() ?? "";
        int exact = list.FindIndex(a => string.Equals(a.DeviceId, clean, StringComparison.OrdinalIgnoreCase));
        if (exact >= 0) return exact;

        if (!string.IsNullOrEmpty(clean))
        {
            list.Add(new NLStreamAudioSourceOption(
                clean,
                clean + StreamSavedFallbackTag14,
                "Dispositivo guardado"));
            return list.Count - 1;
        }

        return list.Count > 0 ? 0 : -1;
    }

    private void StreamAudioToggle14_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingStreamAudio14) return;
        UpdateAudioControlsState14();
        UpdateStreamingPreview14();
    }

    private void StreamAudioOutputSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingStreamAudio14) return;
        if (StreamAudioOutputSelector14?.SelectedItem is NLStreamAudioSourceOption opt)
            _streamSelectedAudioDevice14 = opt.DeviceId;
        UpdateAudioControlsState14();
        UpdateStreamingPreview14();
    }

    private void StreamAudioInputSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingStreamAudio14) return;
        if (StreamAudioInputSelector14?.SelectedItem is NLStreamAudioSourceOption opt)
            _streamSelectedMicDevice14 = opt.DeviceId;
        UpdateAudioControlsState14();
        UpdateStreamingPreview14();
    }

    private string SelectedAudioOutputDevice14() =>
        (StreamAudioOutputSelector14?.SelectedItem as NLStreamAudioSourceOption)?.DeviceId
        ?? _streamSelectedAudioDevice14;

    private string SelectedAudioInputDevice14() =>
        (StreamAudioInputSelector14?.SelectedItem as NLStreamAudioSourceOption)?.DeviceId
        ?? _streamSelectedMicDevice14;

    private void UpdateAudioControlsState14()
    {
        bool sysOn = StreamAudioEnabled14?.IsChecked == true;
        bool micOn = StreamMicEnabled14?.IsChecked == true;

        if (StreamAudioOutputSelector14 is not null)
            StreamAudioOutputSelector14.IsEnabled = sysOn;
        if (StreamAudioInputSelector14 is not null)
            StreamAudioInputSelector14.IsEnabled = micOn;

        if (StreamAudioSourceHint14 is null) return;
        string outLabel = (StreamAudioOutputSelector14?.SelectedItem as NLStreamAudioSourceOption)?.Label ?? "Audio del sistema";
        string inLabel = (StreamAudioInputSelector14?.SelectedItem as NLStreamAudioSourceOption)?.Label ?? "Micrófono";
        StreamAudioSourceHint14.Text = (sysOn, micOn) switch
        {
            (true, true) => $"Se transmitirá y grabará: {outLabel} + {inLabel}.",
            (true, false) => $"Audio activo: {outLabel}.",
            (false, true) => $"Audio activo (solo micrófono): {inLabel}.",
            _ => "Audio desactivado (solo video). Activa al menos una fuente para enviar sonido en transmisión."
        };
    }

    private string CurrentStreamAudioSummary14()
    {
        bool sysOn = StreamAudioEnabled14?.IsChecked == true;
        bool micOn = StreamMicEnabled14?.IsChecked == true;
        string txAudio = (sysOn, micOn) switch
        {
            (true, true) => "Audio TX: Salida + Mic",
            (true, false) => "Audio TX: Activo",
            (false, true) => "Audio TX: Micrófono",
            _ => "Audio TX: Desactivado"
        };
        return _streamPreviewMuted14 ? txAudio + " · Monitor silenciado" : txAudio;
    }

    private void RefreshStreamProfiles14(IReadOnlyList<NLStreamProfile> profiles, string activeProfileName)
    {
        _streamProfiles14 = profiles;
        if (StreamProfileSelector14 is null) return;
        _syncingStreamProfile14 = true;
        try
        {
            var labels = new List<string> { "Sin perfil seleccionado" };
            labels.AddRange(profiles.Select(p => p.Name));
            StreamProfileSelector14.ItemsSource = labels;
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
            StreamProfileSelector14.SelectedIndex = selected;
            if (StreamProfileName14 is not null)
                StreamProfileName14.Text = selected > 0 ? profiles[selected - 1].Name : "";
            if (StreamDeleteProfileButton14 is not null)
                StreamDeleteProfileButton14.IsEnabled = selected > 0;
        }
        finally
        {
            _syncingStreamProfile14 = false;
        }
    }

    private void StreamProfileSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingStreamProfile14 || StreamProfileSelector14 is null) return;
        int idx = StreamProfileSelector14.SelectedIndex - 1;
        if (StreamDeleteProfileButton14 is not null)
            StreamDeleteProfileButton14.IsEnabled = idx >= 0 && idx < _streamProfiles14.Count;
        if (idx < 0 || idx >= _streamProfiles14.Count) return;

        NLStreamProfile profile = _streamProfiles14[idx];
        if (StreamProfileName14 is not null) StreamProfileName14.Text = profile.Name;
        ApplyStreamingSettingsToUi14(profile.Settings);
        TryAutoSaveStreamingSettings14(profile.Settings);
        ShowTopMessage14($"Perfil de stream «{profile.Name}» cargado (incluye clave y ajustes).", NLUIMessageKind14.Info);
    }

    private void StreamSaveProfileButton14_Click(object sender, RoutedEventArgs e)
    {
        string name = StreamProfileName14?.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(name) && StreamProfileSelector14 is not null)
        {
            int idx = StreamProfileSelector14.SelectedIndex - 1;
            if (idx >= 0 && idx < _streamProfiles14.Count)
                name = _streamProfiles14[idx].Name;
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            ShowTopMessage14("Escribe un nombre para guardar el perfil de stream.", NLUIMessageKind14.Warning);
            return;
        }
        try
        {
            NLStreamSettings current = ReadStreamingSettings14();
            NLStreamSettingsCatalog updated = _streamSettingsStore14.SaveProfile(name, current);
            _streamSettings14 = current;
            RefreshStreamProfiles14(updated.Profiles, updated.ActiveProfileName);
            ShowTopMessage14($"Perfil de stream «{name}» y sus claves guardados correctamente.", NLUIMessageKind14.Success);
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: no se pudo guardar el perfil: " + ex.Message, NLUIMessageKind14.Warning);
        }
    }

    private void StreamDeleteProfileButton14_Click(object sender, RoutedEventArgs e)
    {
        int idx = (StreamProfileSelector14?.SelectedIndex ?? 0) - 1;
        string name = idx >= 0 && idx < _streamProfiles14.Count
            ? _streamProfiles14[idx].Name
            : (StreamProfileName14?.Text?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            NLStreamSettingsCatalog updated = _streamSettingsStore14.DeleteProfile(name);
            RefreshStreamProfiles14(updated.Profiles, updated.ActiveProfileName);
            ShowTopMessage14($"Perfil de stream «{name}» eliminado.", NLUIMessageKind14.Info);
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: no se pudo eliminar el perfil: " + ex.Message, NLUIMessageKind14.Warning);
        }
    }

    private void StreamSaveConfigButton14_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            NLStreamSettings current = ReadStreamingSettings14();
            _streamSettingsStore14.Save(current);
            _streamSettings14 = current;
            ShowTopMessage14("Configuración y claves de LIVE / REC guardadas (cifradas localmente).", NLUIMessageKind14.Success);
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: no se pudo guardar la configuración: " + ex.Message, NLUIMessageKind14.Warning);
        }
    }

    private void TryAutoSaveStreamingSettings14(NLStreamSettings settings)
    {
        try
        {
            _streamSettingsStore14.Save(settings);
            _streamSettings14 = settings;
        }
        catch
        {
            // El guardado automático no debe impedir iniciar LIVE/REC.
        }
    }

    private static string StripSavedFallbackTag14(string label)
    {
        string clean = label.Trim();
        int idx = clean.IndexOf(StreamSavedFallbackTag14, StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? clean[..idx].Trim() : clean;
    }

    private NLStreamVideoSource SelectedVideoSource14() => (StreamVideoSourceSelector14?.SelectedIndex ?? 0) switch
    {
        0 => NLStreamVideoSource.VisionEngine,
        1 => NLStreamVideoSource.Desktop,
        2 => NLStreamVideoSource.Window,
        3 => NLStreamVideoSource.Camera,
        4 => NLStreamVideoSource.Custom,
        _ => NLStreamVideoSource.VisionEngine
    };

    private string CurrentVideoSourceSummary14()
    {
        NLStreamVideoSource kind = SelectedVideoSource14();
        string input = StreamVideoSourceInput14?.Text?.Trim() ?? "";
        string? label = null;
        if (StreamVideoSourceDevice14?.SelectedItem is NLStreamVideoSourceOption option &&
            kind != NLStreamVideoSource.Custom &&
            (string.Equals(option.Input, input, StringComparison.OrdinalIgnoreCase) ||
             (kind == NLStreamVideoSource.Desktop &&
              string.IsNullOrEmpty(input) &&
              string.Equals(option.Input, "desktop", StringComparison.OrdinalIgnoreCase))))
        {
            label = StripSavedFallbackTag14(option.Label);
        }
        return NLStreamSettings.DescribeVideoSource(kind, input, label);
    }

    private void StreamVideoSourceSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StreamVideoSourceDevicePanel14 is null || StreamVideoSourceInputPanel14 is null || StreamVideoSourceHint14 is null)
            return;
        if (!_syncingStreamVideoSource14 && _streamCurrentVideoSource14 != NLStreamVideoSource.VisionEngine)
            _streamLastSourceInputs14[_streamCurrentVideoSource14] = StreamVideoSourceInput14?.Text?.Trim() ?? "";
        _streamCurrentVideoSource14 = SelectedVideoSource14();
        PopulateVideoSourceControls14();
        ResetStreamPreviewForSourceChange14();
        UpdateStreamingPreview14();
    }

    private void StreamVideoSourceDevice14_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingStreamVideoSource14 || StreamVideoSourceInput14 is null)
            return;
        if (StreamVideoSourceDevice14?.SelectedItem is NLStreamVideoSourceOption option)
        {
            _streamLastSourceInputs14[option.Kind] = option.Input;
            _streamLastSourceLabels14[option.Kind] = StripSavedFallbackTag14(option.Label);
            _syncingStreamVideoSource14 = true;
            try { StreamVideoSourceInput14.Text = option.Input; }
            finally { _syncingStreamVideoSource14 = false; }
            UpdateVideoSourceHint14(option.Kind, option.Detail);
        }
        ResetStreamPreviewForSourceChange14();
        UpdateStreamingPreview14();
    }

    private void StreamVideoSourceInput14_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_syncingStreamVideoSource14)
        {
            NLStreamVideoSource kind = SelectedVideoSource14();
            if (kind != NLStreamVideoSource.VisionEngine)
                _streamLastSourceInputs14[kind] = StreamVideoSourceInput14?.Text?.Trim() ?? "";
            ResetStreamPreviewForSourceChange14();
            UpdateStreamingPreview14();
        }
    }

    private async void StreamRefreshSourcesButton14_Click(object sender, RoutedEventArgs e) =>
        await RefreshDiscoveredVideoSourcesAsync14(announce: true);

    private async Task RefreshDiscoveredVideoSourcesAsync14(bool announce)
    {
        bool veActive = _visionEngineVE?.StatusVE.VideoStreaming == true;
        IReadOnlyList<NLStreamVideoSourceOption> discovered;
        try
        {
            discovered = await NLStreamingService.DiscoverVideoSourcesAsync(veActive, veActive ? "Señal activa" : null);
        }
        catch
        {
            return;
        }
        if (_closing) return;
        _streamDiscoveredSources14 = discovered;
        PopulateVideoSourceControls14();
        if (announce)
        {
            int displays = _streamDiscoveredSources14.Count(s => s.Kind == NLStreamVideoSource.Desktop);
            int cams = _streamDiscoveredSources14.Count(s => s.Kind == NLStreamVideoSource.Camera);
            int windows = _streamDiscoveredSources14.Count(s => s.Kind == NLStreamVideoSource.Window);
            ShowTopMessage14($"Fuentes de video actualizadas: {displays} pantalla(s), {cams} cámara(s), {windows} ventana(s).");
        }
    }

    private void PopulateVideoSourceControls14()
    {
        if (StreamVideoSourceDevicePanel14 is null ||
            StreamVideoSourceDevice14 is null ||
            StreamVideoSourceInputPanel14 is null ||
            StreamVideoSourceInputLabel14 is null ||
            StreamVideoSourceInput14 is null ||
            StreamVideoSourceHint14 is null)
            return;

        NLStreamVideoSource kind = SelectedVideoSource14();
        _streamCurrentVideoSource14 = kind;
        var matching = _streamDiscoveredSources14.Where(o => o.Kind == kind).ToList();
        string desiredInput = _streamLastSourceInputs14.TryGetValue(kind, out string? rememberedInput)
            ? rememberedInput
            : (StreamVideoSourceInput14.Text?.Trim() ?? "");
        string desiredLabel = _streamLastSourceLabels14.TryGetValue(kind, out string? rememberedLabel)
            ? rememberedLabel
            : "";

        _syncingStreamVideoSource14 = true;
        try
        {
            bool showDevicePicker = kind is NLStreamVideoSource.Desktop or NLStreamVideoSource.Camera or NLStreamVideoSource.Window;
            StreamVideoSourceDevicePanel14.Visibility = showDevicePicker ? Visibility.Visible : Visibility.Collapsed;

            if (showDevicePicker)
            {
                int idx = matching.FindIndex(o =>
                    string.Equals(o.Input, desiredInput, StringComparison.OrdinalIgnoreCase) ||
                    (kind == NLStreamVideoSource.Desktop &&
                     string.IsNullOrEmpty(desiredInput) &&
                     string.Equals(o.Input, "desktop", StringComparison.OrdinalIgnoreCase)));

                if (idx < 0 && !string.IsNullOrWhiteSpace(desiredInput))
                {
                    string baseLabel = !string.IsNullOrWhiteSpace(desiredLabel)
                        ? StripSavedFallbackTag14(desiredLabel)
                        : NLStreamSettings.DescribeVideoSource(kind, desiredInput);
                    matching.Add(new NLStreamVideoSourceOption(
                        kind,
                        desiredInput,
                        baseLabel + StreamSavedFallbackTag14,
                        "Selección guardada (no detectada actualmente)"));
                    idx = matching.Count - 1;
                }
                else if (idx < 0 && matching.Count > 0)
                {
                    idx = 0;
                }

                StreamVideoSourceDevice14.ItemsSource = matching;
                StreamVideoSourceDevice14.SelectedIndex = idx;
                if (idx >= 0 && idx < matching.Count)
                {
                    StreamVideoSourceInput14.Text = matching[idx].Input;
                    _streamLastSourceInputs14[kind] = matching[idx].Input;
                }
                else
                {
                    StreamVideoSourceInput14.Text = desiredInput;
                }
            }

            switch (kind)
            {
                case NLStreamVideoSource.VisionEngine:
                    StreamVideoSourceInputPanel14.Visibility = Visibility.Collapsed;
                    StreamVideoSourceInput14.Text = "";
                    break;
                case NLStreamVideoSource.Desktop:
                    StreamVideoSourceInputPanel14.Visibility = Visibility.Visible;
                    StreamVideoSourceInputLabel14.Text = "Objetivo gdigrab (desktop o desktop:X,Y,W,H)";
                    break;
                case NLStreamVideoSource.Window:
                    StreamVideoSourceInputPanel14.Visibility = Visibility.Visible;
                    StreamVideoSourceInputLabel14.Text = "Título exacto de la ventana";
                    break;
                case NLStreamVideoSource.Camera:
                    StreamVideoSourceInputPanel14.Visibility = Visibility.Visible;
                    StreamVideoSourceInputLabel14.Text = "Dispositivo DirectShow (video=...)";
                    break;
                case NLStreamVideoSource.Custom:
                    StreamVideoSourceInputPanel14.Visibility = Visibility.Visible;
                    StreamVideoSourceInputLabel14.Text = "URL (rtsp://, rtmp://, http://) o ruta de archivo";
                    StreamVideoSourceInput14.Text = desiredInput;
                    break;
            }

            string? detail = (StreamVideoSourceDevice14.SelectedItem as NLStreamVideoSourceOption)?.Detail
                ?? matching.FirstOrDefault()?.Detail;
            UpdateVideoSourceHint14(kind, detail);
        }
        finally
        {
            _syncingStreamVideoSource14 = false;
        }
    }

    private void UpdateVideoSourceHint14(NLStreamVideoSource kind, string? detail)
    {
        if (StreamVideoSourceHint14 is null) return;
        StreamVideoSourceHint14.Text = kind switch
        {
            NLStreamVideoSource.VisionEngine => _visionEngineVE?.StatusVE.VideoStreaming == true
                ? "VisionEngine activo: LIVE (RTMP) y REC (MKV) usarán directamente el video del teléfono."
                : "Inicia VER PANTALLA en VisionEngine para transmitir o grabar la señal del teléfono.",
            NLStreamVideoSource.Desktop => "Captura el escritorio de Windows (gdigrab) para LIVE (RTMP) y REC (MKV).",
            NLStreamVideoSource.Window => string.IsNullOrWhiteSpace(detail)
                ? "Selecciona una ventana detectada o escribe su título exacto."
                : $"Ventana seleccionada ({detail}).",
            NLStreamVideoSource.Camera => string.IsNullOrWhiteSpace(detail)
                ? "Usa una cámara USB o capturadora HDMI (DirectShow)."
                : $"Dispositivo detectado ({detail}).",
            NLStreamVideoSource.Custom => "Acepta flujos RTSP/RTMP/SRT/HTTP o archivos locales para LIVE y REC.",
            _ => ""
        };
    }

    private void AttachWindowsVisionFrameHook14()
    {
        VECoreEngine? engine = _visionEngineVE;
        VEVideoManager? video = engine?.RuntimeVE?.VideoVE;

        lock (_streamVeHookGate14)
        {
            if (!ReferenceEquals(_streamHookedVeEngine14, engine))
            {
                if (_streamHookedVeEngine14 is not null)
                    _streamHookedVeEngine14.StatusChangedVE -= OnWindowsVisionEngineStatusForStream14;
                _streamHookedVeEngine14 = engine;
                if (engine is not null)
                    engine.StatusChangedVE += OnWindowsVisionEngineStatusForStream14;
            }

            if (ReferenceEquals(_streamHookedVeVideo14, video))
                return;

            if (_streamHookedVeVideo14 is not null)
            {
                _streamHookedVeVideo14.FrameDecodedVE -= OnWindowsVisionFrameForStream14;
                _streamHookedVeVideo14 = null;
            }

            if (video is not null)
            {
                video.FrameDecodedVE += OnWindowsVisionFrameForStream14;
                _streamHookedVeVideo14 = video;
            }
        }
    }

    private bool ShouldKeepWindowsVisionFrameHook14() =>
        !_closing && (
            _streamActionBusy14 ||
            _streaming14.IsLive ||
            _streaming14.IsRecording ||
            (_streamPreviewActive14 && _streamCurrentVideoSource14 == NLStreamVideoSource.VisionEngine));

    private void OnWindowsVisionEngineStatusForStream14(object? sender, VECoreStatus status)
    {
        if (_closing) return;
        if (ShouldKeepWindowsVisionFrameHook14())
            AttachWindowsVisionFrameHook14();
    }

    private void DetachWindowsVisionFrameHook14()
    {
        lock (_streamVeHookGate14)
        {
            if (_streamHookedVeEngine14 is not null)
            {
                _streamHookedVeEngine14.StatusChangedVE -= OnWindowsVisionEngineStatusForStream14;
                _streamHookedVeEngine14 = null;
            }
            if (_streamHookedVeVideo14 is not null)
            {
                _streamHookedVeVideo14.FrameDecodedVE -= OnWindowsVisionFrameForStream14;
                _streamHookedVeVideo14 = null;
            }
        }
        lock (_streamVeFrameGate14)
        {
            _streamVeRgba14 = null;
            _streamVeWidth14 = 0;
            _streamVeHeight14 = 0;
            _streamVeSeq14 = 0;
        }
    }

    private void OnWindowsVisionFrameForStream14(object? sender, VEVideoFrame frame)
    {
        if (frame.IsDisposedVE) return;
        try
        {
            frame.ValidateForRendererVE();
            int w = frame.Width;
            int h = frame.Height;
            if (w < 2 || h < 2 || w > 8192 || h > 8192) return;

            byte[] rgba = new byte[checked(w * h * 4)];
            byte[] yRow = new byte[w];
            bool planar = frame.PixelFormat == VEVideoPixelFormat.Yuv420P;
            bool nv21 = frame.PixelFormat == VEVideoPixelFormat.Nv21;
            bool hd = h > 576 || w > 1024;
            byte[] uRow = new byte[planar ? (w + 1) / 2 : ((w + 1) / 2) * 2];
            byte[] vRow = planar ? new byte[(w + 1) / 2] : Array.Empty<byte>();

            for (int row = 0; row < h; row++)
            {
                Marshal.Copy(IntPtr.Add(frame.Plane0, row * frame.Pitch0), yRow, 0, yRow.Length);
                if ((row & 1) == 0)
                {
                    Marshal.Copy(IntPtr.Add(frame.Plane1, (row / 2) * frame.Pitch1), uRow, 0, uRow.Length);
                    if (planar)
                        Marshal.Copy(IntPtr.Add(frame.Plane2, (row / 2) * frame.Pitch2), vRow, 0, vRow.Length);
                }

                for (int x = 0; x < w; x++)
                {
                    int chroma = x / 2;
                    int uu = planar ? uRow[chroma] : uRow[chroma * 2 + (nv21 ? 1 : 0)];
                    int vv = planar ? vRow[chroma] : uRow[chroma * 2 + (nv21 ? 0 : 1)];
                    int c = yRow[x] - 16;
                    int d = uu - 128;
                    int e = vv - 128;
                    int offset = (row * w + x) * 4;
                    rgba[offset] = (byte)Math.Clamp((298 * c + (hd ? 459 : 409) * e + 128) >> 8, 0, 255);
                    rgba[offset + 1] = (byte)Math.Clamp((298 * c - (hd ? 55 : 100) * d - (hd ? 136 : 208) * e + 128) >> 8, 0, 255);
                    rgba[offset + 2] = (byte)Math.Clamp((298 * c + (hd ? 541 : 516) * d + 128) >> 8, 0, 255);
                    rgba[offset + 3] = 255;
                }
            }

            lock (_streamVeFrameGate14)
            {
                _streamVeRgba14 = rgba;
                _streamVeWidth14 = w;
                _streamVeHeight14 = h;
                _streamVeSeq14++;
            }
        }
        catch { }
    }

    private bool TryGetWindowsVisionStreamFrame14(ref long lastSequence, ref byte[]? rgbaBuffer, out int width, out int height, out bool updated)
    {
        if (ShouldKeepWindowsVisionFrameHook14())
        {
            VECoreEngine? currentEngine = _visionEngineVE;
            VEVideoManager? currentVideo = currentEngine?.RuntimeVE?.VideoVE;
            if (!ReferenceEquals(_streamHookedVeEngine14, currentEngine) ||
                !ReferenceEquals(_streamHookedVeVideo14, currentVideo))
            {
                AttachWindowsVisionFrameHook14();
            }
        }

        lock (_streamVeFrameGate14)
        {
            if (_streamVeRgba14 is null || _streamVeWidth14 < 2 || _streamVeHeight14 < 2)
            {
                (width, height, updated) = (0, 0, false);
                return false;
            }

            width = _streamVeWidth14;
            height = _streamVeHeight14;
            updated = lastSequence != _streamVeSeq14;
            if (updated || rgbaBuffer is null || rgbaBuffer.Length != _streamVeRgba14.Length)
            {
                if (rgbaBuffer is null || rgbaBuffer.Length != _streamVeRgba14.Length)
                    rgbaBuffer = new byte[_streamVeRgba14.Length];
                Buffer.BlockCopy(_streamVeRgba14, 0, rgbaBuffer, 0, _streamVeRgba14.Length);
                lastSequence = _streamVeSeq14;
            }
            return true;
        }
    }

    private async Task EnsureWindowsVisionFrameReadyAsync()
    {
        AttachWindowsVisionFrameHook14();
        if (_visionEngineVE?.StatusVE.VideoStreaming != true) return;
        for (int i = 0; i < 30; i++)
        {
            lock (_streamVeFrameGate14)
            {
                if (_streamVeRgba14 is not null && _streamVeWidth14 >= 2 && _streamVeHeight14 >= 2)
                    return;
            }
            await Task.Delay(50);
        }
    }

    private void StreamModeSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateStreamingPanels14();

    private void UpdateStreamingPanels14()
    {
        // SelectedIndex="0" on StreamModeSelector14 fires SelectionChanged during InitializeComponent()
        // before downstream controls in StreamingPage14 are instantiated.
        if (StreamModeSelector14 is null || StreamRtmpPanel14 is null || StreamObsPanel14 is null)
            return;

        bool obs = StreamModeSelector14.SelectedIndex == 1;
        StreamRtmpPanel14.Visibility = obs ? Visibility.Collapsed : Visibility.Visible;
        StreamObsPanel14.Visibility = obs ? Visibility.Visible : Visibility.Collapsed;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingState14()
    {
        if (StreamStateText14 is null || StreamStartButton14 is null || StreamStopButton14 is null)
            return;

        bool live = _streaming14.IsLive;
        NLStreamMonitorSample? lastSample = _streaming14.LastSample;
        NLStreamMonitorState? sampleState = lastSample?.State;
        if (sampleState == NLStreamMonitorState.Error)
        {
            StreamStateText14.Text = lastSample!.StateLabel;
            StreamStateText14.Foreground = new SolidColorBrush(WpfColor.FromRgb(0xF8, 0x71, 0x71));
        }
        else if (live && sampleState == NLStreamMonitorState.NoSignal)
        {
            StreamStateText14.Text = lastSample!.StateLabel;
            StreamStateText14.Foreground = new SolidColorBrush(WpfColor.FromRgb(0xFB, 0xBF, 0x24));
        }
        else if (live && sampleState == NLStreamMonitorState.Reconnecting)
        {
            StreamStateText14.Text = lastSample!.StateLabel;
            StreamStateText14.Foreground = new SolidColorBrush(WpfColor.FromRgb(0xFB, 0xBF, 0x24));
        }
        else
        {
            StreamStateText14.Text = live ? "En vivo" : "Detenido";
            StreamStateText14.Foreground = live
                ? new SolidColorBrush(WpfColor.FromRgb(0x22, 0xc5, 0x5e))
                : new SolidColorBrush(WpfColor.FromRgb(0xa8, 0xb7, 0xca));
        }

        StreamStartButton14.IsEnabled = !live && !_streamActionBusy14;
        StreamStopButton14.IsEnabled = live && !_streamActionBusy14;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingMonitor14(NLStreamMonitorSample sample)
    {
        if (sample is null ||
            StreamMonitorFps14 is null ||
            StreamMonitorBitrate14 is null ||
            StreamMonitorDuration14 is null ||
            StreamMonitorHealth14 is null ||
            StreamMonitorDetail14 is null)
            return;

        StreamMonitorFps14.Text = sample.FpsLabel;
        StreamMonitorBitrate14.Text = sample.BitrateLabel;
        StreamMonitorDuration14.Text = sample.DurationLabel;
        StreamMonitorHealth14.Text = sample.State switch
        {
            NLStreamMonitorState.Error => sample.StateLabel,
            NLStreamMonitorState.NoSignal => sample.StateLabel,
            NLStreamMonitorState.Reconnecting => sample.HealthLabel == "—"
                ? sample.StateLabel
                : $"{sample.StateLabel} ({sample.HealthLabel})",
            NLStreamMonitorState.Active => sample.HealthLabel == "—"
                ? sample.StateLabel
                : sample.HealthLabel,
            _ => "En espera"
        };
        StreamMonitorDetail14.Text = string.IsNullOrWhiteSpace(sample.Detail)
            ? (sample.IsActive ? "Señal activa reportada por el codificador." : sample.StateLabel)
            : sample.Detail;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingPreview14()
    {
        if (StreamPreviewBadge14 is null ||
            StreamPreviewTitle14 is null ||
            StreamPreviewSub14 is null ||
            StreamPreviewMeta14 is null ||
            StreamModeSelector14 is null ||
            StreamMonitorFps14 is null ||
            StreamMonitorBitrate14 is null)
            return;
        bool live = _streaming14.IsLive;
        bool veRec = _visionEngineVE?.RuntimeVE?.RecordingVE.StatusVE.Recording == true;
        bool rec = _streaming14.IsRecording || veRec;
        string sourceSummary = CurrentVideoSourceSummary14();
        string aspect = _streamPreviewPortrait14 ? "9:16" : "16:9";
        if (StreamPreviewRecButton14 is not null)
        {
            StreamPreviewRecButton14.Content = rec ? "■ Detener Rec" : "● Grabar MKV";
            StreamPreviewRecButton14.IsEnabled = !_streamRecBusy14;
        }
        StreamPreviewBadge14.Text = live && rec
            ? "● LIVE + REC MKV"
            : live
                ? "● EN VIVO · " + sourceSummary.ToUpperInvariant()
                : rec
                    ? "● GRABANDO MKV · " + sourceSummary.ToUpperInvariant()
                    : "FUENTE · " + sourceSummary.ToUpperInvariant();
        StreamPreviewBadge14.Foreground = live
            ? new SolidColorBrush(WpfColor.FromRgb(0xF8, 0x71, 0x71))
            : rec
                ? new SolidColorBrush(WpfColor.FromRgb(0xFB, 0xBF, 0x24))
                : new SolidColorBrush(WpfColor.FromRgb(0xCB, 0xD5, 0xE1));
        StreamPreviewTitle14.Text = live
            ? $"Monitor activo ({_streamPreviewMode14}) · {sourceSummary}"
            : rec
                ? $"Grabando MKV · {sourceSummary}"
                : $"Fuente seleccionada: {sourceSummary}";
        StreamPreviewSub14.Text = live
            ? $"FPS: {StreamMonitorFps14.Text} · Bitrate: {StreamMonitorBitrate14.Text} · {CurrentStreamAudioSummary14()}"
            : rec
                ? $"Grabación Matroska en curso desde {sourceSummary} · {CurrentStreamAudioSummary14()}"
                : $"Inicia LIVE o REC MKV para transmitir o grabar desde {sourceSummary} · {CurrentStreamAudioSummary14()}";
        StreamPreviewMeta14.Text = $"Fuente: {sourceSummary} · {aspect} · {(StreamModeSelector14.SelectedIndex == 1 ? "OBS WebSocket" : "RTMP directo")} · {_streamPreviewMode14}";
    }

    private async void StreamPreviewRecButton14_Click(object sender, RoutedEventArgs e)
    {
        if (_streamRecBusy14) return;
        _streamRecBusy14 = true;
        if (StreamPreviewRecButton14 is not null)
            StreamPreviewRecButton14.IsEnabled = false;
        try
        {
            if (_streaming14.IsRecording)
            {
                await _streaming14.StopRecordingAsync();
                ShowTopMessage14("REC: grabación detenida.");
            }
            else if (_visionEngineVE?.RuntimeVE?.RecordingVE is { } veRecorder && veRecorder.StatusVE.Recording)
            {
                string saved = await veRecorder.StopAsync();
                ShowTopMessage14("REC: grabación guardada en " + Path.GetFileName(saved));
            }
            else
            {
                NLStreamSettings recSettings = ReadStreamingSettings14();
                TryAutoSaveStreamingSettings14(recSettings);

                if (recSettings.VideoSource == NLStreamVideoSource.VisionEngine)
                {
                    bool wantsPcOrMicAudio = recSettings.MicrophoneEnabled ||
                        (recSettings.AudioEnabled &&
                         !string.IsNullOrWhiteSpace(recSettings.AudioDevice) &&
                         !string.Equals(recSettings.AudioDevice, NLStreamingService.VisionEngineAudioDevice, StringComparison.OrdinalIgnoreCase));
                    bool wantsNoAudio = !recSettings.AudioEnabled && !recSettings.MicrophoneEnabled;

                    if (!wantsPcOrMicAudio &&
                        !wantsNoAudio &&
                        string.IsNullOrWhiteSpace(recSettings.RecordingDirectory) &&
                        _visionEngineVE?.RuntimeVE?.RecordingVE is { CanRecord: true } rec)
                    {
                        rec.Start();
                        ShowTopMessage14("REC: grabando VisionEngine en MKV.");
                        return;
                    }

                    await EnsureWindowsVisionFrameReadyAsync();
                }

                if (recSettings.VideoSource == NLStreamVideoSource.Camera)
                    StopDevicePreviewProcess14();
                string dir = !string.IsNullOrWhiteSpace(recSettings.RecordingDirectory)
                    ? recSettings.RecordingDirectory
                    : Path.Combine(NLControlFileStorage.PcRoot, "Videos");
                string saved = await _streaming14.StartRecordingAsync(recSettings, dir);
                ShowTopMessage14("REC: grabando en " + Path.GetFileName(saved));
            }
        }
        catch (Exception ex)
        {
            ShowTopMessage14("REC: " + ex.Message, NLUIMessageKind14.Warning);
        }
        finally
        {
            _streamRecBusy14 = false;
            if (StreamPreviewRecButton14 is not null)
                StreamPreviewRecButton14.IsEnabled = true;
            UpdateStreamingPreview14();
        }
    }

    private void StreamPreviewMode14_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string mode })
        {
            _streamPreviewMode14 = mode;
            UpdateStreamingPreview14();
        }
    }

    private void StreamPreviewMute14_Click(object sender, RoutedEventArgs e)
    {
        _streamPreviewMuted14 = !_streamPreviewMuted14;
        _visionEngineVE?.RuntimeVE?.AudioVE?.SetMutedVE(_streamPreviewMuted14);
        StreamPreviewMute14.Content = _streamPreviewMuted14 ? "Monitor Mute" : "Audio ON";
        UpdateStreamingPreview14();
    }

    private void StreamPreviewAspect14_Click(object sender, RoutedEventArgs e)
    {
        _streamPreviewPortrait14 = !_streamPreviewPortrait14;
        StreamPreviewAspect14.Content = _streamPreviewPortrait14 ? "9:16" : "16:9";
        if (StreamPreviewViewport14 is not null)
            StreamPreviewViewport14.Height = _streamPreviewPortrait14 ? 340 : 270;
        UpdateStreamingPreview14();
    }

    private void StreamChatFilter14_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string filter })
        {
            _streamChatFilter14 = filter;
            RenderStreamChat14();
        }
    }

    private void StreamChatClear14_Click(object sender, RoutedEventArgs e)
    {
        _streamChatItems14.Clear();
        RenderStreamChat14();
    }

    private void StreamChatSend14_Click(object sender, RoutedEventArgs e) => SendStreamChatMessage14();

    private void StreamChatInput14_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendStreamChatMessage14();
        }
    }

    private void SendStreamChatMessage14()
    {
        string text = (StreamChatInput14.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return;
        _streamChatItems14.Add(("HOST", WpfColor.FromRgb(0x0E, 0x74, 0x90), "NOVORA", DateTime.Now.ToString("HH:mm"), text));
        StreamChatInput14.Text = string.Empty;
        RenderStreamChat14();
    }

    private void RenderStreamChat14()
    {
        if (StreamChatList14 is null || StreamChatCount14 is null || StreamChatScroll14 is null)
            return;
        StreamChatList14.Children.Clear();
        var filtered = _streamChatFilter14 == "Todos"
            ? _streamChatItems14
            : _streamChatItems14.Where(m => m.Plat == _streamChatFilter14).ToList();
        StreamChatCount14.Text = $"{filtered.Count} msgs";
        if (filtered.Count == 0)
        {
            StreamChatList14.Children.Add(new TextBlock
            {
                Text = "Sin comentarios todavía. Los mensajes del live aparecerán aquí.",
                Style = (Style)FindResource("NvCaptionStyle")
            });
            return;
        }
        foreach (var item in filtered)
        {
            var row = new StackPanel { Orientation = WpfOrientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(new Border
            {
                Background = new SolidColorBrush(item.BadgeColor),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock { Text = item.Plat, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WpfBrushes.White }
            });
            row.Children.Add(new TextBlock
            {
                Text = $"{item.Time} {item.User}: ",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (WpfBrush)FindResource("TextBrush")
            });
            row.Children.Add(new TextBlock
            {
                Text = item.Text,
                FontSize = 12,
                Foreground = (WpfBrush)FindResource("TextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            StreamChatList14.Children.Add(row);
        }
        StreamChatScroll14.ScrollToEnd();
    }

    private NLStreamSettings ReadStreamingSettings14()
    {
        NLStreamSettings baseline = _streamSettings14;
        return baseline with
        {
            Mode = StreamModeSelector14.SelectedIndex == 1 ? NLStreamMode.ObsWebSocket : NLStreamMode.Rtmp,
            VideoSource = SelectedVideoSource14(),
            VideoSourceInput = StreamVideoSourceInput14?.Text?.Trim() ?? "",
            VideoSourceLabel = CurrentVideoSourceSummary14(),
            RtmpUrl = StreamRtmpUrl14.Text.Trim(),
            RtmpKey = StreamRtmpKey14.Password.Trim(),
            BitrateKbps = ParsePositive14(StreamBitrate14.Text, baseline.BitrateKbps),
            Fps = ParsePositive14(StreamFps14.Text, baseline.Fps),
            ObsHost = string.IsNullOrWhiteSpace(StreamObsHost14.Text) ? "127.0.0.1" : StreamObsHost14.Text.Trim(),
            ObsPort = ParsePositive14(StreamObsPort14.Text, baseline.ObsPort),
            ObsPassword = StreamObsPassword14.Password,
            AudioEnabled = StreamAudioEnabled14?.IsChecked == true,
            AudioDevice = SelectedAudioOutputDevice14(),
            MicrophoneEnabled = StreamMicEnabled14?.IsChecked == true,
            MicrophoneDevice = SelectedAudioInputDevice14()
        };
    }

    private static int ParsePositive14(string? text, int fallback) =>
        int.TryParse(text, out int value) && value > 0 ? value : fallback;

    private async void StreamStartButton14_Click(object sender, RoutedEventArgs e)
    {
        if (_streamActionBusy14) return;
        _streamActionBusy14 = true;
        UpdateStreamingState14();
        try
        {
            NLStreamSettings settings = ReadStreamingSettings14();
            TryAutoSaveStreamingSettings14(settings);
            if (settings.Mode == NLStreamMode.Rtmp && settings.VideoSource == NLStreamVideoSource.VisionEngine)
                await EnsureWindowsVisionFrameReadyAsync();
            if (settings.Mode == NLStreamMode.Rtmp && settings.VideoSource == NLStreamVideoSource.Camera)
                StopDevicePreviewProcess14();
            await _streaming14.StartAsync(settings);
        }
        catch (Exception ex)
        {
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            ShowTopMessage14("Streaming: " + ex.Message, NLUIMessageKind14.Warning);
        }
        finally
        {
            _streamActionBusy14 = false;
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            UpdateStreamingState14();
        }
    }

    private async void StreamStopButton14_Click(object sender, RoutedEventArgs e)
    {
        if (_streamActionBusy14) return;
        _streamActionBusy14 = true;
        UpdateStreamingState14();
        try
        {
            await _streaming14.StopAsync(ReadStreamingSettings14());
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: " + ex.Message, NLUIMessageKind14.Warning);
        }
        finally
        {
            _streamActionBusy14 = false;
            if (!ShouldKeepWindowsVisionFrameHook14())
                DetachWindowsVisionFrameHook14();
            UpdateStreamingState14();
        }
    }

    private void OnStreamingPageIsVisibleChanged14(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_closing)
        {
            StopStreamingPreview14();
            return;
        }

        if (e.NewValue is true)
            StartStreamingPreview14();
        else
            StopStreamingPreview14();
    }

    private void OnWindowClosingStopStreamPreview14(object? sender, CancelEventArgs e) =>
        StopStreamingPreview14();

    private void OnWindowClosedStopStreamPreview14(object? sender, EventArgs e)
    {
        if (StreamingPage14 is not null)
            StreamingPage14.IsVisibleChanged -= OnStreamingPageIsVisibleChanged14;
        Closing -= OnWindowClosingStopStreamPreview14;
        Closed -= OnWindowClosedStopStreamPreview14;
        StopStreamingPreview14();
    }

    private void StartStreamingPreview14()
    {
        if (_closing || _streamPreviewActive14)
            return;

        _streamPreviewActive14 = true;
        Interlocked.Increment(ref _streamPreviewGeneration14);
        _streamPreviewVeSeq14 = 0;
        _streamDevicePreviewRenderedSeq14 = 0;

        if (_streamCurrentVideoSource14 == NLStreamVideoSource.VisionEngine)
            AttachWindowsVisionFrameHook14();

        if (_streamPreviewTimer14 is null)
        {
            _streamPreviewTimer14 = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(75)
            };
            _streamPreviewTimer14.Tick += StreamPreviewTimer14_Tick;
        }

        _streamPreviewTimer14.Start();
        PollStreamingPreviewFrame14();
    }

    private void StopStreamingPreview14()
    {
        _streamPreviewActive14 = false;
        Interlocked.Increment(ref _streamPreviewGeneration14);

        if (_streamPreviewTimer14 is not null)
            _streamPreviewTimer14.Stop();

        StopDevicePreviewProcess14();

        if (!ShouldKeepWindowsVisionFrameHook14())
            DetachWindowsVisionFrameHook14();

        ClearStreamPreviewImage14(releaseBitmap: true);
    }

    private void ResetStreamPreviewForSourceChange14()
    {
        Interlocked.Increment(ref _streamPreviewGeneration14);
        _streamPreviewVeSeq14 = 0;
        _streamDevicePreviewRenderedSeq14 = 0;
        _streamDevicePreviewRetryAfterUtc14 = DateTimeOffset.MinValue;
        StopDevicePreviewProcess14();

        if (ShouldKeepWindowsVisionFrameHook14())
            AttachWindowsVisionFrameHook14();
        else
            DetachWindowsVisionFrameHook14();

        ClearStreamPreviewImage14(releaseBitmap: false);

        if (_streamPreviewActive14 && !_closing)
            PollStreamingPreviewFrame14();
    }

    private void ClearStreamPreviewImage14(bool releaseBitmap)
    {
        _streamPreviewHasFrame14 = false;
        if (StreamPreviewImage14 is not null)
        {
            if (releaseBitmap)
                StreamPreviewImage14.Source = null;
            StreamPreviewImage14.Visibility = Visibility.Collapsed;
        }
        if (StreamPreviewPlaceholder14 is not null)
            StreamPreviewPlaceholder14.Visibility = Visibility.Visible;

        if (releaseBitmap)
        {
            _streamPreviewBitmap14 = null;
            _streamPreviewBitmapWidth14 = 0;
            _streamPreviewBitmapHeight14 = 0;
            _streamPreviewVeRgba14 = null;
            _streamPreviewBgra14 = null;
            _streamPreviewGdiScratch14 = null;
        }
    }

    private void RenderBgraPreviewFrame14(byte[] bgra, int width, int height)
    {
        if (!_streamPreviewActive14 || _closing || StreamPreviewImage14 is null)
            return;
        if (width < 2 || height < 2 || bgra.Length < width * height * 4)
            return;

        if (_streamPreviewBitmap14 is null ||
            _streamPreviewBitmapWidth14 != width ||
            _streamPreviewBitmapHeight14 != height)
        {
            _streamPreviewBitmap14 = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            _streamPreviewBitmapWidth14 = width;
            _streamPreviewBitmapHeight14 = height;
            StreamPreviewImage14.Source = _streamPreviewBitmap14;
        }

        _streamPreviewBitmap14.WritePixels(new Int32Rect(0, 0, width, height), bgra, width * 4, 0);
        if (!_streamPreviewHasFrame14)
        {
            _streamPreviewHasFrame14 = true;
            StreamPreviewImage14.Visibility = Visibility.Visible;
            if (StreamPreviewPlaceholder14 is not null)
                StreamPreviewPlaceholder14.Visibility = Visibility.Collapsed;
        }
    }

    private void StreamPreviewTimer14_Tick(object? sender, EventArgs e)
    {
        if (!_streamPreviewActive14 || _closing || StreamingPage14?.IsVisible != true)
        {
            StopStreamingPreview14();
            return;
        }
        PollStreamingPreviewFrame14();
    }

    private void PollStreamingPreviewFrame14()
    {
        if (!_streamPreviewActive14 || _closing)
            return;

        NLStreamVideoSource kind = SelectedVideoSource14();
        string input = StreamVideoSourceInput14?.Text?.Trim() ?? "";

        switch (kind)
        {
            case NLStreamVideoSource.VisionEngine:
            {
                StopDevicePreviewProcess14();
                if (_visionEngineVE?.StatusVE.VideoStreaming != true)
                {
                    if (_streamPreviewHasFrame14)
                        ClearStreamPreviewImage14(releaseBitmap: false);
                    return;
                }

                AttachWindowsVisionFrameHook14();
                if (!TryGetWindowsVisionStreamFrame14(ref _streamPreviewVeSeq14, ref _streamPreviewVeRgba14, out int srcW, out int srcH, out bool updated) ||
                    _streamPreviewVeRgba14 is null || srcW < 2 || srcH < 2)
                {
                    return;
                }

                if (!updated && _streamPreviewHasFrame14)
                    return;

                ComputePreviewDimensions14(srcW, srcH, StreamPreviewMaxWidth14, StreamPreviewMaxHeight14, out int dstW, out int dstH);
                int required = checked(dstW * dstH * 4);
                if (_streamPreviewBgra14 is null || _streamPreviewBgra14.Length != required)
                    _streamPreviewBgra14 = new byte[required];

                ConvertRgbaToBgraScaled14(_streamPreviewVeRgba14, srcW, srcH, _streamPreviewBgra14, dstW, dstH);
                RenderBgraPreviewFrame14(_streamPreviewBgra14, dstW, dstH);
                break;
            }

            case NLStreamVideoSource.Desktop:
            case NLStreamVideoSource.Window:
            {
                StopDevicePreviewProcess14();
                if (Interlocked.CompareExchange(ref _streamPreviewCaptureBusy14, 1, 0) != 0)
                    return;

                long generation = Volatile.Read(ref _streamPreviewGeneration14);
                _ = Task.Run(() =>
                {
                    try
                    {
                        byte[]? frameBuf = _streamPreviewGdiScratch14;
                        bool ok = kind == NLStreamVideoSource.Desktop
                            ? CaptureDesktopGdiBgra14(input, ref frameBuf, out int w, out int h)
                            : CaptureWindowGdiBgra14(input, ref frameBuf, out w, out h);
                        _streamPreviewGdiScratch14 = frameBuf;

                        if (generation != Volatile.Read(ref _streamPreviewGeneration14))
                            return;

                        if (ok && frameBuf is not null && w >= 2 && h >= 2)
                        {
                            byte[] copy = new byte[checked(w * h * 4)];
                            Buffer.BlockCopy(frameBuf, 0, copy, 0, copy.Length);
                            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                            {
                                if (generation == Volatile.Read(ref _streamPreviewGeneration14))
                                    RenderBgraPreviewFrame14(copy, w, h);
                            }));
                        }
                        else
                        {
                            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                            {
                                if (generation == Volatile.Read(ref _streamPreviewGeneration14) && _streamPreviewHasFrame14)
                                    ClearStreamPreviewImage14(releaseBitmap: false);
                            }));
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _streamPreviewCaptureBusy14, 0);
                    }
                });
                break;
            }

            case NLStreamVideoSource.Camera:
            case NLStreamVideoSource.Custom:
            {
                // DirectShow cameras on Windows are exclusive; do not compete with an active LIVE/REC ffmpeg process.
                if (kind == NLStreamVideoSource.Camera &&
                    (_streaming14.IsLive || _streaming14.IsRecording || _streamActionBusy14 || _streamRecBusy14))
                {
                    StopDevicePreviewProcess14();
                    if (_streamPreviewHasFrame14)
                        ClearStreamPreviewImage14(releaseBitmap: false);
                    return;
                }

                EnsureDevicePreviewProcess14(kind, input);

                byte[]? latest = null;
                lock (_streamDevicePreviewGate14)
                {
                    if (_streamDevicePreviewFrame14 is not null &&
                        (_streamDevicePreviewRenderedSeq14 != _streamDevicePreviewSeq14 || !_streamPreviewHasFrame14))
                    {
                        latest = new byte[_streamDevicePreviewFrame14.Length];
                        Buffer.BlockCopy(_streamDevicePreviewFrame14, 0, latest, 0, latest.Length);
                        _streamDevicePreviewRenderedSeq14 = _streamDevicePreviewSeq14;
                    }
                }

                if (latest is not null)
                    RenderBgraPreviewFrame14(latest, StreamDevicePreviewWidth14, StreamDevicePreviewHeight14);
                break;
            }
        }
    }

    private void EnsureDevicePreviewProcess14(NLStreamVideoSource kind, string rawInput)
    {
        string input = rawInput.Trim();
        if (input.Length == 0 || input.Length > 500 || input.StartsWith('-') || input.Any(char.IsControl))
        {
            StopDevicePreviewProcess14();
            return;
        }

        string key = $"{kind}:{input}";
        lock (_streamDevicePreviewGate14)
        {
            if (_streamDevicePreviewProc14 is { HasExited: false } &&
                string.Equals(_streamDevicePreviewKey14, key, StringComparison.Ordinal))
            {
                return;
            }
            if (DateTimeOffset.UtcNow < _streamDevicePreviewRetryAfterUtc14)
                return;
        }

        StopDevicePreviewProcess14();

        string ffmpeg = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom ? custom : "ffmpeg";
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-loglevel");
        psi.ArgumentList.Add("error");

        if (kind == NLStreamVideoSource.Camera)
        {
            string device = input.StartsWith("video=", StringComparison.OrdinalIgnoreCase)
                ? input
                : "video=" + input;
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("dshow");
            psi.ArgumentList.Add("-framerate");
            psi.ArgumentList.Add("15");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(device);
        }
        else
        {
            if (!input.Contains("://", StringComparison.Ordinal))
                psi.ArgumentList.Add("-re");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(input);
        }

        psi.ArgumentList.Add("-an");
        psi.ArgumentList.Add("-vf");
        psi.ArgumentList.Add(
            $"fps=12,scale={StreamDevicePreviewWidth14}:{StreamDevicePreviewHeight14}:force_original_aspect_ratio=decrease," +
            $"pad={StreamDevicePreviewWidth14}:{StreamDevicePreviewHeight14}:(ow-iw)/2:(oh-ih)/2:color=0x070D17");
        psi.ArgumentList.Add("-pix_fmt");
        psi.ArgumentList.Add("bgra");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("rawvideo");
        psi.ArgumentList.Add("pipe:1");

        var cts = new CancellationTokenSource();
        Process? proc = null;
        try
        {
            proc = Process.Start(psi);
        }
        catch
        {
            cts.Dispose();
            lock (_streamDevicePreviewGate14)
                _streamDevicePreviewRetryAfterUtc14 = DateTimeOffset.UtcNow.AddSeconds(5);
            return;
        }

        if (proc is null)
        {
            cts.Dispose();
            lock (_streamDevicePreviewGate14)
                _streamDevicePreviewRetryAfterUtc14 = DateTimeOffset.UtcNow.AddSeconds(5);
            return;
        }

        lock (_streamDevicePreviewGate14)
        {
            _streamDevicePreviewProc14 = proc;
            _streamDevicePreviewCts14 = cts;
            _streamDevicePreviewKey14 = key;
            _streamDevicePreviewFrame14 = null;
            _streamDevicePreviewSeq14 = 0;
            _streamDevicePreviewRenderedSeq14 = 0;
        }

        _ = Task.Run(async () =>
        {
            const int frameBytes = StreamDevicePreviewWidth14 * StreamDevicePreviewHeight14 * 4;
            byte[] readBuf = new byte[frameBytes];
            try
            {
                _ = proc.StandardError.ReadToEndAsync(cts.Token);
                Stream stdout = proc.StandardOutput.BaseStream;
                while (!cts.IsCancellationRequested)
                {
                    int filled = 0;
                    while (filled < frameBytes)
                    {
                        int n = await stdout.ReadAsync(readBuf.AsMemory(filled, frameBytes - filled), cts.Token).ConfigureAwait(false);
                        if (n <= 0) return;
                        filled += n;
                    }

                    lock (_streamDevicePreviewGate14)
                    {
                        if (!ReferenceEquals(_streamDevicePreviewProc14, proc))
                            return;
                        _streamDevicePreviewFrame14 ??= new byte[frameBytes];
                        Buffer.BlockCopy(readBuf, 0, _streamDevicePreviewFrame14, 0, frameBytes);
                        _streamDevicePreviewSeq14++;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                lock (_streamDevicePreviewGate14)
                {
                    if (ReferenceEquals(_streamDevicePreviewProc14, proc))
                    {
                        _streamDevicePreviewRetryAfterUtc14 = DateTimeOffset.UtcNow.AddSeconds(3);
                    }
                }
            }
        });
    }

    private void StopDevicePreviewProcess14()
    {
        Process? proc;
        CancellationTokenSource? cts;
        lock (_streamDevicePreviewGate14)
        {
            proc = _streamDevicePreviewProc14;
            cts = _streamDevicePreviewCts14;
            _streamDevicePreviewProc14 = null;
            _streamDevicePreviewCts14 = null;
            _streamDevicePreviewKey14 = null;
            _streamDevicePreviewFrame14 = null;
            _streamDevicePreviewSeq14 = 0;
            _streamDevicePreviewRenderedSeq14 = 0;
        }

        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
            cts.Dispose();
        }

        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                    proc.Kill(entireProcessTree: true);
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static void ComputePreviewDimensions14(int srcW, int srcH, int maxW, int maxH, out int dstW, out int dstH)
    {
        if (srcW <= maxW && srcH <= maxH)
        {
            dstW = Math.Max(2, srcW);
            dstH = Math.Max(2, srcH);
            return;
        }

        double scale = Math.Min((double)maxW / srcW, (double)maxH / srcH);
        dstW = Math.Max(2, (int)Math.Round(srcW * scale));
        dstH = Math.Max(2, (int)Math.Round(srcH * scale));
    }

    private static void ConvertRgbaToBgraScaled14(byte[] rgba, int srcW, int srcH, byte[] bgra, int dstW, int dstH)
    {
        if (srcW == dstW && srcH == dstH)
        {
            int pixelCount = srcW * srcH;
            for (int i = 0; i < pixelCount; i++)
            {
                int off = i * 4;
                bgra[off] = rgba[off + 2];
                bgra[off + 1] = rgba[off + 1];
                bgra[off + 2] = rgba[off];
                bgra[off + 3] = 255;
            }
            return;
        }

        for (int y = 0; y < dstH; y++)
        {
            int sy = Math.Min(srcH - 1, (int)((long)y * srcH / dstH));
            int srcRow = sy * srcW * 4;
            int dstRow = y * dstW * 4;
            for (int x = 0; x < dstW; x++)
            {
                int sx = Math.Min(srcW - 1, (int)((long)x * srcW / dstW));
                int sOff = srcRow + sx * 4;
                int dOff = dstRow + x * 4;
                bgra[dOff] = rgba[sOff + 2];
                bgra[dOff + 1] = rgba[sOff + 1];
                bgra[dOff + 2] = rgba[sOff];
                bgra[dOff + 3] = 255;
            }
        }
    }

    private static bool CaptureDesktopGdiBgra14(string input, ref byte[]? buffer, out int dstW, out int dstH) =>
        StreamPreviewGdiNative14.CaptureDesktopBgra(input, StreamPreviewMaxWidth14, StreamPreviewMaxHeight14, ref buffer, out dstW, out dstH);

    private static bool CaptureWindowGdiBgra14(string title, ref byte[]? buffer, out int dstW, out int dstH) =>
        StreamPreviewGdiNative14.CaptureWindowBgra(title, StreamPreviewMaxWidth14, StreamPreviewMaxHeight14, ref buffer, out dstW, out dstH);

    private static class StreamPreviewGdiNative14
    {
        private const int SmXVirtualScreen = 76;
        private const int SmYVirtualScreen = 77;
        private const int SmCxVirtualScreen = 78;
        private const int SmCyVirtualScreen = 79;
        private const int SmCxScreen = 0;
        private const int SmCyScreen = 1;
        private const int Halftone = 4;
        private const uint SrcCopy = 0x00CC0020;
        private const uint CaptureBlt = 0x40000000;
        private const uint DibRgbColors = 0;
        private const uint BiRgb = 0;
        private const uint PwRenderFullContent = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct GdiRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public BitmapInfoHeader bmiHeader;
            public uint bmiColors;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out GdiRect lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLengthW(IntPtr hWnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, [Out] char[] lpString, int nMaxCount);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int cx, int cy);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr ho);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BitBlt(
            IntPtr hdc, int x, int y, int cx, int cy,
            IntPtr hdcSrc, int x1, int y1, uint rop);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool StretchBlt(
            IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest,
            IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);

        [DllImport("gdi32.dll")]
        private static extern int SetStretchBltMode(IntPtr hdc, int mode);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr lppt);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(
            IntPtr hdc,
            IntPtr hbm,
            uint start,
            uint cLines,
            [Out] byte[] lpvBits,
            ref BitmapInfo lpbmi,
            uint usage);

        private static bool ExtractTopDownBgra(IntPtr hdc, IntPtr hBitmap, int width, int height, ref byte[]? buffer)
        {
            int byteCount = checked(width * height * 4);
            if (buffer is null || buffer.Length < byteCount)
                buffer = new byte[byteCount];

            var bmi = new BitmapInfo
            {
                bmiHeader = new BitmapInfoHeader
                {
                    biSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    biWidth = width,
                    biHeight = -height, // Top-down 32bpp BGRA
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = BiRgb,
                    biSizeImage = (uint)byteCount
                }
            };

            int lines = GetDIBits(hdc, hBitmap, 0, (uint)height, buffer, ref bmi, DibRgbColors);
            if (lines <= 0)
                return false;

            for (int i = 3; i < byteCount; i += 4)
                buffer[i] = 255;

            return true;
        }

        public static bool CaptureDesktopBgra(string input, int maxW, int maxH, ref byte[]? buffer, out int dstW, out int dstH)
        {
            dstW = 0;
            dstH = 0;

            int srcX;
            int srcY;
            int srcW;
            int srcH;
            if (NLStreamingService.TryParseWindowsMonitorSpec(input, out int mx, out int my, out int mw, out int mh))
            {
                srcX = mx;
                srcY = my;
                srcW = mw;
                srcH = mh;
            }
            else
            {
                srcX = GetSystemMetrics(SmXVirtualScreen);
                srcY = GetSystemMetrics(SmYVirtualScreen);
                srcW = GetSystemMetrics(SmCxVirtualScreen);
                srcH = GetSystemMetrics(SmCyVirtualScreen);
                if (srcW < 2 || srcH < 2)
                {
                    srcX = 0;
                    srcY = 0;
                    srcW = GetSystemMetrics(SmCxScreen);
                    srcH = GetSystemMetrics(SmCyScreen);
                }
            }

            if (srcW < 2 || srcH < 2 || srcW > 16384 || srcH > 16384)
                return false;

            ComputePreviewDimensions14(srcW, srcH, maxW, maxH, out dstW, out dstH);

            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                screenDc = GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return false;

                memDc = CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return false;

                hBitmap = CreateCompatibleBitmap(screenDc, dstW, dstH);
                if (hBitmap == IntPtr.Zero) return false;

                oldBitmap = SelectObject(memDc, hBitmap);
                if (oldBitmap == IntPtr.Zero) return false;

                bool copied;
                if (dstW == srcW && dstH == srcH)
                {
                    copied = BitBlt(memDc, 0, 0, dstW, dstH, screenDc, srcX, srcY, SrcCopy | CaptureBlt);
                }
                else
                {
                    SetStretchBltMode(memDc, Halftone);
                    SetBrushOrgEx(memDc, 0, 0, IntPtr.Zero);
                    copied = StretchBlt(memDc, 0, 0, dstW, dstH, screenDc, srcX, srcY, srcW, srcH, SrcCopy | CaptureBlt);
                }

                if (!copied) return false;

                // Deselect bitmap before calling GetDIBits per Win32 GDI contract.
                SelectObject(memDc, oldBitmap);
                oldBitmap = IntPtr.Zero;

                return ExtractTopDownBgra(memDc, hBitmap, dstW, dstH, ref buffer);
            }
            finally
            {
                if (memDc != IntPtr.Zero && oldBitmap != IntPtr.Zero)
                    SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero)
                    DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero)
                    DeleteDC(memDc);
                if (screenDc != IntPtr.Zero)
                    ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static IntPtr FindWindowHandleByTitle(string title)
        {
            string target = title.Trim();
            if (target.Length == 0)
                return IntPtr.Zero;

            IntPtr exactMatch = IntPtr.Zero;
            IntPtr partialMatch = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd))
                    return true;

                int len = GetWindowTextLengthW(hWnd);
                if (len <= 0 || len > 500)
                    return true;

                char[] buf = new char[len + 1];
                int copied = GetWindowTextW(hWnd, buf, buf.Length);
                if (copied <= 0)
                    return true;

                string current = new string(buf, 0, copied).Trim();
                if (string.Equals(current, target, StringComparison.OrdinalIgnoreCase))
                {
                    exactMatch = hWnd;
                    return false;
                }
                if (partialMatch == IntPtr.Zero && current.Contains(target, StringComparison.OrdinalIgnoreCase))
                    partialMatch = hWnd;

                return true;
            }, IntPtr.Zero);

            return exactMatch != IntPtr.Zero ? exactMatch : partialMatch;
        }

        public static bool CaptureWindowBgra(string title, int maxW, int maxH, ref byte[]? buffer, out int dstW, out int dstH)
        {
            dstW = 0;
            dstH = 0;

            IntPtr hWnd = FindWindowHandleByTitle(title);
            if (hWnd == IntPtr.Zero || IsIconic(hWnd))
                return false;

            if (!GetWindowRect(hWnd, out GdiRect rect))
                return false;

            int srcW = rect.Right - rect.Left;
            int srcH = rect.Bottom - rect.Top;
            if (srcW < 2 || srcH < 2 || srcW > 16384 || srcH > 16384)
                return false;

            ComputePreviewDimensions14(srcW, srcH, maxW, maxH, out dstW, out dstH);

            IntPtr windowDc = IntPtr.Zero;
            IntPtr srcMemDc = IntPtr.Zero;
            IntPtr srcBitmap = IntPtr.Zero;
            IntPtr srcOldBitmap = IntPtr.Zero;
            IntPtr dstMemDc = IntPtr.Zero;
            IntPtr dstBitmap = IntPtr.Zero;
            IntPtr dstOldBitmap = IntPtr.Zero;
            try
            {
                windowDc = GetWindowDC(hWnd);
                if (windowDc == IntPtr.Zero) return false;

                srcMemDc = CreateCompatibleDC(windowDc);
                if (srcMemDc == IntPtr.Zero) return false;

                srcBitmap = CreateCompatibleBitmap(windowDc, srcW, srcH);
                if (srcBitmap == IntPtr.Zero) return false;

                srcOldBitmap = SelectObject(srcMemDc, srcBitmap);
                if (srcOldBitmap == IntPtr.Zero) return false;

                bool captured = PrintWindow(hWnd, srcMemDc, PwRenderFullContent)
                    || PrintWindow(hWnd, srcMemDc, 0)
                    || BitBlt(srcMemDc, 0, 0, srcW, srcH, windowDc, 0, 0, SrcCopy);
                if (!captured) return false;

                if (dstW == srcW && dstH == srcH)
                {
                    SelectObject(srcMemDc, srcOldBitmap);
                    srcOldBitmap = IntPtr.Zero;
                    return ExtractTopDownBgra(srcMemDc, srcBitmap, dstW, dstH, ref buffer);
                }

                dstMemDc = CreateCompatibleDC(windowDc);
                if (dstMemDc == IntPtr.Zero) return false;

                dstBitmap = CreateCompatibleBitmap(windowDc, dstW, dstH);
                if (dstBitmap == IntPtr.Zero) return false;

                dstOldBitmap = SelectObject(dstMemDc, dstBitmap);
                if (dstOldBitmap == IntPtr.Zero) return false;

                SetStretchBltMode(dstMemDc, Halftone);
                SetBrushOrgEx(dstMemDc, 0, 0, IntPtr.Zero);
                if (!StretchBlt(dstMemDc, 0, 0, dstW, dstH, srcMemDc, 0, 0, srcW, srcH, SrcCopy))
                    return false;

                SelectObject(dstMemDc, dstOldBitmap);
                dstOldBitmap = IntPtr.Zero;
                return ExtractTopDownBgra(dstMemDc, dstBitmap, dstW, dstH, ref buffer);
            }
            finally
            {
                if (dstMemDc != IntPtr.Zero && dstOldBitmap != IntPtr.Zero)
                    SelectObject(dstMemDc, dstOldBitmap);
                if (dstBitmap != IntPtr.Zero)
                    DeleteObject(dstBitmap);
                if (dstMemDc != IntPtr.Zero)
                    DeleteDC(dstMemDc);
                if (srcMemDc != IntPtr.Zero && srcOldBitmap != IntPtr.Zero)
                    SelectObject(srcMemDc, srcOldBitmap);
                if (srcBitmap != IntPtr.Zero)
                    DeleteObject(srcBitmap);
                if (srcMemDc != IntPtr.Zero)
                    DeleteDC(srcMemDc);
                if (windowDc != IntPtr.Zero)
                    ReleaseDC(hWnd, windowDc);
            }
        }
    }
}
