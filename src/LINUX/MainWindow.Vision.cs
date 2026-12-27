using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using NOVORA.Control;
using NOVORA.Linux.VisionEngine;
using AvaloniaControl = Avalonia.Controls.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private bool _veLoading;
    private bool _veBuilt;
    private readonly ComboBox _veAcceleration = new();
    private readonly ComboBox _veBackend = new() { IsEnabled = false };
    private readonly StackPanel _veCustomPanel = new() { IsVisible = false, Spacing = 8 };
    private readonly ComboBox _veCustomVendor = new();
    private readonly ComboBox _veCustomBackend = new();
    private readonly ComboBox _vePresentation = new() { ItemsSource=new[]{"Ventana", "Pantalla completa"} };
    private readonly ComboBox _veMonitor = new();
    private readonly ComboBox _veAudio = new();
    private readonly CheckBox _veAudioEnabled = new() { Content="Reproducir y capturar audio Android" };
    private readonly CheckBox _veInput = new() { Content="Teclado, ratón y touchpad de la laptop" };
    private readonly CheckBox _veLatency = new() { Content="Decoder de baja latencia" };
    private readonly CheckBox _veVsync = new() { Content="Sincronizar presentación con el monitor (VSync)" };
    private readonly TextBlock _veDiagnostic = new() { TextWrapping=Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _veRecording = new() { TextWrapping=Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _veFiles = new() { TextWrapping=Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _veDirectories = new() { TextWrapping=Avalonia.Media.TextWrapping.Wrap };
    private readonly Button _veStart = new() { Content="Solicitar pantalla a Android" };
    private readonly Button _veRecord = new() { Content="Iniciar grabación MKV" };
    private readonly Button _veRecordStop = new() { Content="Finalizar grabación" };
    private readonly Button _veSend = new() { Content="Enviar archivos" };
    private readonly Button _veSendFolder = new() { Content="Enviar carpeta" };
    private readonly Button _veCancelSend = new() { Content="Cancelar envío" };
    private CancellationTokenSource? _veTransfer;
    private LinuxVisionSettings? _veDisplayed;

    private AvaloniaControl BuildFunctionalVisionPage()
    {
        _veBuilt=true; _veLoading=true;
        var content=PageContent();

        // Fila superior (2 columnas): SESIÓN + PERFIL
        var session = new StackPanel { Spacing = 8 };
        session.Children.Add(Label("SESIÓN", "BlueBrush", 11, true));
        session.Children.Add(SectionTitle("Elige cómo ver y escuchar la pantalla del teléfono."));
        _visionMessage.Margin = new Thickness(0, 4, 0, 8);
        _visionMessage.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        session.Children.Add(_visionMessage);
        _veStart.Content = "INICIAR VE"; _veStart.MinWidth = 150; _veStart.Height = 40;
        _veStart.HorizontalAlignment = HorizontalAlignment.Left;
        StylePrimaryButton(_veStart);
        _veStart.Click += async (_, _) => await ToggleHomeVisionAsync();
        _visionStopButton.Click += async (_, _) => await StopVisionAsync();
        session.Children.Add(_veStart);
        var sessionCard = Card(session); sessionCard.Margin = new Thickness(0);

        _visionProfileSelector.ItemsSource = VisionProfiles;
        _visionResolutionSelector.ItemsSource = CaptureResolutions;
        _visionFpsSelector.ItemsSource = CaptureFrameRates;
        _visionBitrateSelector.ItemsSource = CaptureBitrates;
        var profile = new StackPanel { Spacing = 8 };
        profile.Children.Add(Label("PERFIL", "BlueBrush", 11, true));
        profile.Children.Add(SectionTitle("Calidad y perfil"));
        profile.Children.Add(Caption("Selecciona el perfil de transmisión para esta sesión."));
        _visionProfileSelector.Margin = new Thickness(0, 4, 0, 0);
        profile.Children.Add(_visionProfileSelector);
        profile.Children.Add(Caption("El perfil se aplica al iniciar o reconectar la transmisión."));
        var profileCard = Card(profile); profileCard.Margin = new Thickness(0);

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*"), Margin = new Thickness(0, 0, 0, 14) };
        topRow.Children.Add(sessionCard);
        Grid.SetColumn(profileCard, 2);
        topRow.Children.Add(profileCard);
        content.Children.Add(topRow);

        // Fila inferior (3 columnas): ACELERACIÓN FORZADA + SALIDAS + AJUSTAR CALIDAD MANUALMENTE
        var diagnostics = new StackPanel { Spacing = 8 };
        diagnostics.Children.Add(Label("ACELERACIÓN", "BlueBrush", 11, true));
        diagnostics.Children.Add(SectionTitle("Uso de tarjeta gráfica (GPU)"));
        diagnostics.Children.Add(_veDiagnostic);
        diagnostics.Children.Add(VeFields(("Modo", _veAcceleration), ("Usando ahora", _veBackend)));
        var customize = FlatButton("Personalizar");
        customize.Click += (_, _) =>
        {
            _veCustomPanel.IsVisible = !_veCustomPanel.IsVisible;
            if (_veCustomPanel.IsVisible) SyncCustomAccelerationUi();
        };
        _veCustomVendor.ItemsSource = NLAccelerationProfile.VendorsFor(LinuxVisionAcceleration.Platform)
            .Select(NLAccelerationProfile.VendorName).ToArray();
        _veCustomVendor.SelectedIndex = 0;
        _veCustomVendor.SelectionChanged += (_, _) => PopulateCustomBackends();
        PopulateCustomBackends();
        _veCustomPanel.Children.Add(VeFields(("Proveedor", _veCustomVendor), ("Backend", _veCustomBackend)));
        var saveCustom = FlatButton("Guardar");
        saveCustom.Click += (_, _) => SaveCustomAcceleration();
        var clearCustom = FlatButton("Automático");
        clearCustom.Click += (_, _) => VeAction(() =>
        {
            _host.ConfigureVisionSettings(_host.VisionSettings with
            {
                Acceleration = "Automatic", CustomAcceleration = null, HardwareBackend = LinuxVisionAcceleration.DefaultBackend
            });
            SyncVisionUi();
        });
        _veCustomPanel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { saveCustom, clearCustom } });
        var probe = FlatButton("Probar GPU");
        probe.Click += async (_, _) =>
        {
            probe.IsEnabled = false; _veDiagnostic.Text = "Comprobando si tu GPU es compatible...";
            try
            {
                var backends = await Task.Run(() => LinuxVisionAcceleration.ProbeAsync(CancellationToken.None));
                _veDiagnostic.Text = string.Join("\n", backends.Select(b => b.Name switch
                {
                    "cuda" => $"NVIDIA (CUDA): {(b.Available ? "Listo" : "No disponible")}",
                    "vaapi" => $"VA-API: {(b.Available ? "Listo" : "No disponible")}",
                    "qsv" => $"Intel (QSV): {(b.Available ? "Listo" : "No disponible")}",
                    "vulkan" => $"Vulkan: {(b.Available ? "Listo" : "No disponible")}",
                    "videotoolbox" => $"Apple (VideoToolbox): {(b.Available ? "Listo" : "No disponible")}",
                    _ => $"{b.Name}: {(b.Available ? "Listo" : "No disponible")}"
                }));
            }
            catch (Exception ex) { _veDiagnostic.Text = ex.Message; }
            finally { probe.IsEnabled = true; }
        };
        diagnostics.Children.Add(new WrapPanel { Children = { probe, customize } });
        diagnostics.Children.Add(_veCustomPanel);
        var diagCard = Card(diagnostics); diagCard.Margin = new Thickness(0);

        var outputs = new StackPanel { Spacing = 6 };
        outputs.Children.Add(Label("SALIDAS", "BlueBrush", 11, true));
        outputs.Children.Add(SectionTitle("Monitor y audio"));
        outputs.Children.Add(Caption("Destino de ventana y reproducción de audio."));
        outputs.Children.Add(Caption("Monitor")); outputs.Children.Add(_veMonitor);
        outputs.Children.Add(Caption("Presentación")); outputs.Children.Add(_vePresentation);
        outputs.Children.Add(Caption("Salida de audio")); outputs.Children.Add(_veAudio);
        var refresh = FlatButton("Actualizar"); refresh.Click += (_, _) => RefreshVeOutputs();
        refresh.Margin = new Thickness(0, 6, 0, 0);
        outputs.Children.Add(refresh);
        var outputsCard = Card(outputs); outputsCard.Margin = new Thickness(0);

        var quality = new StackPanel { Spacing = 6 };
        quality.Children.Add(Label("CALIDAD", "BlueBrush", 11, true));
        quality.Children.Add(SectionTitle("Ajustar calidad manualmente"));
        quality.Children.Add(Caption("Resolución, bitrate y FPS objetivo."));
        quality.Children.Add(VeFields(("Resolución", _visionResolutionSelector), ("FPS", _visionFpsSelector), ("Bitrate", _visionBitrateSelector)));
        _veVsync.Content = "Presentación dinámica";
        _veLatency.Content = "Baja latencia";
        quality.Children.Add(_veVsync);
        quality.Children.Add(_veLatency);
        quality.Children.Add(_veAudioEnabled);
        quality.Children.Add(_veInput);
        var saveCustomProfile = FlatButton("Guardar perfil personalizado");
        saveCustomProfile.Margin = new Thickness(0, 8, 0, 0);
        saveCustomProfile.HorizontalAlignment = HorizontalAlignment.Left;
        saveCustomProfile.Click += (_, _) => SaveCustomVideoProfileFromUi();
        quality.Children.Add(saveCustomProfile);
        var qualityCard = Card(quality); qualityCard.Margin = new Thickness(0);

        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*") };
        bottomRow.Children.Add(diagCard);
        Grid.SetColumn(outputsCard, 2);
        bottomRow.Children.Add(outputsCard);
        Grid.SetColumn(qualityCard, 4);
        bottomRow.Children.Add(qualityCard);
        content.Children.Add(bottomRow);
        content.Children.Add(_visionSettingsStatus);

        // Mantener handlers de grabación/envío disponibles para LIVE / REC e Integración
        _veRecord.Click += (_, _) => VeAction(_host.StartVisionRecording);
        _veRecordStop.Click += async (_, _) => { try { if (_host.VisionRuntime is { } runtime) await runtime.StopRecordingAsync(); } catch (Exception ex) { _veRecording.Text = ex.Message; } };
        _veSend.Click += async (_, _) => await SendVisionSelectionAsync(false);
        _veSendFolder.Click += async (_, _) => await SendVisionSelectionAsync(true);
        _veCancelSend.Click += (_, _) => _veTransfer?.Cancel();

        foreach (var combo in new[]{_visionResolutionSelector,_visionFpsSelector,_visionBitrateSelector})
        { StyleSelector(combo); combo.SelectionChanged += (_,_)=>SaveVisionFromUi(asCustomProfile: true); }
        foreach (var combo in new[]{_veAcceleration,_veBackend,_veMonitor,_veAudio,_vePresentation})
        { StyleSelector(combo); combo.SelectionChanged += (_,_)=>SaveVisionFromUi(asCustomProfile: false); }
        _visionProfileSelector.SelectionChanged += (_,_)=>
        {
            if (_veLoading || _visionProfileSelector.SelectedItem is not string profile) return;
            VeAction(()=>
            {
                var old=_host.VisionSettings; var preset=LinuxVisionSettings.ForProfile(profile, old);
                _host.ConfigureVisionSettings(old with { Profile=preset.Profile,Bitrate=preset.Bitrate,MaxSize=preset.MaxSize,Fps=preset.Fps,
                    Acceleration=preset.Acceleration,HardwareBackend=preset.HardwareBackend,LowLatency=preset.LowLatency,VSync=preset.VSync,
                    CustomVideoProfile=old.CustomVideoProfile });
                SyncVisionUi();
            });
        };
        StyleSelector(_visionProfileSelector);
        foreach (var check in new[]{_veAudioEnabled,_veInput}) check.IsCheckedChanged += (_,_)=>SaveVisionFromUi(asCustomProfile: false);
        foreach (var check in new[]{_veLatency,_veVsync}) check.IsCheckedChanged += (_,_)=>SaveVisionFromUi(asCustomProfile: true);
        _host.VisionSettingsChanged += ()=>Dispatcher.UIThread.Post(SyncVisionUi);
        RefreshVeOutputs(); SyncVisionUi(); _veLoading=false;
        RefreshFunctionalVisionState();
        return ScrollPage(content);
    }
    private AvaloniaControl VeCard(string title, params (string Label,ComboBox Control)[] fields) =>
        Card(new StackPanel { Spacing=8, Children={SectionTitle(title),VeFields(fields)} });
    private static Expander VeExpander(string title,AvaloniaControl content) => new()
    {
        Header=title, IsExpanded=false, Margin=new Thickness(0,0,0,14),Content=Card(content)
    };
    private AvaloniaControl VeFields(params (string Label,ComboBox Control)[] fields)
    {
        var grid=new Grid();
        for(int i=0;i<fields.Length;i++)
        {
            if(i>0) grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(16)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1,GridUnitType.Star)));
            var (label,control)=fields[i];
            control.HorizontalAlignment=HorizontalAlignment.Stretch;
            control.Margin=new Thickness(0,8,0,0);
            var field=new StackPanel { Children={SectionTitle(label),control} };
            Grid.SetColumn(field,i*2);grid.Children.Add(field);
        }
        return grid;
    }

    private void VeAction(Action action)
    {
        try { action(); _visionSettingsStatus.Text="Operación completada. Los cambios de captura y salida se aplican a la siguiente sesión."; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        { _visionSettingsStatus.Text=ex.Message; }
        RefreshFunctionalVisionState();
    }
    private void RefreshVeOutputs()
    {
        bool loading=_veLoading; _veLoading=true;
        try
        {
            var settings=_host.VisionSettings;
            var monitors=LinuxSdlDevices.Monitors().ToList();
            var audio=LinuxSdlDevices.AudioOutputs().ToList();
            if (monitors.All(m=>m.Id!=settings.MonitorId)) monitors.Add(new(settings.MonitorId,"Monitor guardado no conectado; elige otra salida"));
            if (audio.All(a=>a.Id!=settings.AudioDeviceId)) audio.Add(new(settings.AudioDeviceId,"Audio guardado no conectado; elige otra salida"));
            _veMonitor.ItemsSource=monitors; _veAudio.ItemsSource=audio;
            _veMonitor.SelectedItem=VeOutputSelection(monitors,settings.MonitorId,settings.MonitorName); _veAudio.SelectedItem=VeOutputSelection(audio,settings.AudioDeviceId,settings.AudioDeviceName);
        }
        catch (Exception ex) { _veDiagnostic.Text="No se pudieron consultar las salidas: "+ex.Message; }
        finally { _veLoading=loading; }
    }
    private static LinuxOutputDevice? VeOutputSelection(IEnumerable<LinuxOutputDevice> devices,uint id,string name)
    {
        if (id==0 && string.IsNullOrEmpty(name)) return devices.FirstOrDefault(d=>d.Id==0);
        var named=devices.Where(d=>d.Name==name && d.Id!=0).ToArray();
        return named.Length==1 ? named[0] : devices.FirstOrDefault(d=>d.Id==id);
    }
    private void SyncVisionUi()
    {
        if (!_veBuilt) return;
        bool loading=_veLoading; _veLoading=true;
        try
        {
            var s=_host.VisionSettings; _veDisplayed=s;
            _visionProfileSelector.SelectedItem=VisionProfiles.FirstOrDefault(p=>LinuxVisionSettings.ProfileId(p)==s.Profile);
            _visionResolutionSelector.SelectedItem=s.MaxSize.ToString(); _visionFpsSelector.SelectedItem=s.Fps.ToString(); _visionBitrateSelector.SelectedItem=s.Bitrate;
            var accelerationOptions=s.AccelerationOptions;
            _veAcceleration.ItemsSource=accelerationOptions.Select(o=>o.Label).ToArray();
            _veAcceleration.SelectedItem=s.Acceleration=="Software"
                ? accelerationOptions[^1].Label
                : accelerationOptions.Count>1 ? accelerationOptions[0].Label : accelerationOptions[^1].Label;
            SyncCustomAccelerationUi();
            string resolvedBackend=ResolvedBackend(s);
            _veBackend.ItemsSource=new[]{ resolvedBackend }; _veBackend.SelectedItem=resolvedBackend;
            _vePresentation.SelectedIndex=s.Fullscreen?1:0; _veAudioEnabled.IsChecked=s.AudioEnabled; _veInput.IsChecked=s.RemoteInput;
            _veLatency.IsChecked=s.LowLatency; _veVsync.IsChecked=s.VSync;
            if (_veMonitor.ItemsSource is IEnumerable<LinuxOutputDevice> monitors) _veMonitor.SelectedItem=VeOutputSelection(monitors,s.MonitorId,s.MonitorName);
            if (_veAudio.ItemsSource is IEnumerable<LinuxOutputDevice> audio) _veAudio.SelectedItem=VeOutputSelection(audio,s.AudioDeviceId,s.AudioDeviceName);
            _veDirectories.Text=$"Grabaciones: {s.RecordingDirectory}\nRecibidos: {s.ReceiveDirectory}";
        }
        finally { _veLoading=loading; }
    }
    private void SyncCustomAccelerationUi()
    {
        var custom=_host.VisionSettings.CustomAcceleration;
        if (custom is null)
        {
            _veCustomVendor.SelectedItem=NLAccelerationProfile.VendorName(LinuxVisionAcceleration.Vendor);
            PopulateCustomBackends();
            return;
        }
        _veCustomVendor.SelectedItem=NLAccelerationProfile.VendorName(custom.Vendor);
        PopulateCustomBackends();
        string[] backends=BackendsForCustomVendor();
        int index=Array.FindIndex(backends,b=>string.Equals(b,custom.Backend,StringComparison.OrdinalIgnoreCase));
        if (index>=0) _veCustomBackend.SelectedIndex=index;
    }

    private string[] BackendsForCustomVendor()
    {
        string vendorName=_veCustomVendor.SelectedItem as string ?? "Nvidia";
        return NLAccelerationProfile.BackendsFor(NLAccelerationProfile.NormalizeVendor(vendorName),
            LinuxVisionAcceleration.Platform).ToArray();
    }

    private void PopulateCustomBackends()
    {
        _veCustomBackend.ItemsSource=BackendsForCustomVendor().Select(BackendLabelFor).ToArray();
        _veCustomBackend.SelectedIndex=0;
    }

    private static string BackendLabelFor(string backend) => backend switch
    {
        "cuda" or "nvdec" or "NvidiaNvdec" => "Hardware · NVDEC/CUDA",
        "qsv" => "Hardware · QSV",
        "vaapi" or "amf" => "Hardware · VAAPI/AMF",
        "videotoolbox" => "Hardware · VideoToolbox",
        _ => "Software"
    };

    private void SaveCustomAcceleration()
    {
        string vendorName=_veCustomVendor.SelectedItem as string ?? "";
        string[] backends=BackendsForCustomVendor();
        int index=_veCustomBackend.SelectedIndex;
        if (index<0 || index>=backends.Length) return;
        NLAccelerationCustomProfile? custom=NLAccelerationProfile.CreateCustom(
            LinuxVisionAcceleration.Platform, vendorName, backends[index]);
        if (custom is null)
        {
            SetMessage("Perfil personalizado no válido para esta plataforma.","#fbbf24");
            return;
        }
        VeAction(()=>
        {
            _host.ConfigureVisionSettings(_host.VisionSettings with
            {
                Acceleration="Custom", CustomAcceleration=custom, HardwareBackend=custom.Backend
            });
            SyncVisionUi();
        });
    }

    private static string ResolvedBackend(LinuxVisionSettings settings)
    {
        var options=LinuxVisionAcceleration.Options(settings);
        return (settings.Acceleration=="Software" || options.Count==1 ? options[^1] : options[0]).Backend;
    }

    private void SaveCustomVideoProfileFromUi()
    {
        if (_veLoading || _visionBitrateSelector.SelectedItem is not string bitrate ||
            !int.TryParse(_visionResolutionSelector.SelectedItem as string, out int size) ||
            !int.TryParse(_visionFpsSelector.SelectedItem as string, out int fps)) return;
        VeAction(() =>
        {
            var updated = (_host.VisionSettings with
            {
                Bitrate = bitrate,
                MaxSize = size,
                Fps = fps,
                LowLatency = _veLatency.IsChecked == true,
                VSync = _veVsync.IsChecked == true
            }).WithSavedCustomProfile();
            _host.ConfigureVisionSettings(updated);
            SyncVisionUi();
            SetMessage($"Perfil de video Personalizado guardado ({size} px · {fps} FPS · {bitrate}).", "#4ade80");
        });
    }

    private void SaveVisionFromUi(bool asCustomProfile = false)
    {
        if (_veLoading || _visionProfileSelector.SelectedItem is not string profile || _visionBitrateSelector.SelectedItem is not string bitrate ||
            !int.TryParse(_visionResolutionSelector.SelectedItem as string,out int size) || !int.TryParse(_visionFpsSelector.SelectedItem as string,out int fps)) return;
        string profileId=asCustomProfile ? "Custom" : LinuxVisionSettings.ProfileId(profile);
        string selectedAcceleration=_veAcceleration.SelectedItem as string ?? "Software";
        bool software=selectedAcceleration.StartsWith("Software", StringComparison.Ordinal);
        bool customAccel=selectedAcceleration.StartsWith("Personalizado", StringComparison.Ordinal);
        NLAccelerationCustomProfile? customProfile=customAccel ? _host.VisionSettings.CustomAcceleration : null;
        bool lowLatency = _veLatency.IsChecked == true;
        bool vsync = _veVsync.IsChecked == true;
        LinuxCustomVideoProfile? savedCustomVideo = profileId == "Custom"
            ? new LinuxCustomVideoProfile(bitrate, size, fps, lowLatency, vsync)
            : _host.VisionSettings.CustomVideoProfile;
        VeAction(()=>
        {
            _host.ConfigureVisionSettings(_host.VisionSettings with {
                Profile=profileId,Bitrate=bitrate,MaxSize=size,Fps=fps,
                CustomVideoProfile=savedCustomVideo,
                Acceleration=software ? "Software" : customAccel ? "Custom" : "Automatic",
                CustomAcceleration=customProfile,
                HardwareBackend=software ? "software" : customProfile?.Backend ?? LinuxVisionAcceleration.DefaultBackend,
                MonitorId=(_veMonitor.SelectedItem as LinuxOutputDevice)?.Id ?? 0,
                AudioDeviceId=(_veAudio.SelectedItem as LinuxOutputDevice)?.Id ?? 0,
                MonitorName=(_veMonitor.SelectedItem as LinuxOutputDevice) is { Id: not 0 } monitor ? monitor.Name : "",
                AudioDeviceName=(_veAudio.SelectedItem as LinuxOutputDevice) is { Id: not 0 } output ? output.Name : "",Fullscreen=_vePresentation.SelectedIndex==1,
                AudioEnabled=_veAudioEnabled.IsChecked==true,RemoteInput=_veInput.IsChecked==true,LowLatency=lowLatency,VSync=vsync });
            if (asCustomProfile) SyncVisionUi();
        });
    }
    private void RefreshFunctionalVisionState()
    {
        if (!_veBuilt) return;
        if (_veDisplayed!=_host.VisionSettings) SyncVisionUi();
        var runtime=_host.VisionRuntime; bool recording=_host.VisionRecording;
        _veStart.IsEnabled=true;
        _veStart.Content=_host.HasVisionSession || _host.VisionRequested ? "DETENER PANTALLA" : "VER PANTALLA";
        _veRecord.IsEnabled=_host.VisionState=="Streaming" && !recording;
        _veRecordStop.IsEnabled=recording;
        _veSend.IsEnabled=_veSendFolder.IsEnabled=runtime?.Files.IsConnected==true && _veTransfer is null;
        _veCancelSend.IsEnabled=_veTransfer is not null;
        _veRecording.Text=runtime?.Recorder.Status ?? "Grabación detenida.";
        _veFiles.Text=runtime?.Files.Status ?? "Archivos: inicia una sesión VE.";
    }
    private async Task ChooseVisionDirectoryAsync(bool recording)
    {
        var folders=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title=recording ? "Guardar grabaciones en" : "Recibir archivos en",AllowMultiple=false });
        if (folders.Count==0 || folders[0].TryGetLocalPath() is not { } path) return;
        VeAction(()=>_host.ConfigureVisionSettings(recording ? _host.VisionSettings with { RecordingDirectory=path } : _host.VisionSettings with { ReceiveDirectory=path }));
        SyncVisionUi();
    }
    private async Task SendVisionSelectionAsync(bool folder)
    {
        if (_host.VisionRuntime is not { } runtime || _veTransfer is not null) return;
        var paths=new List<string>();
        if (folder)
        {
            var picked=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title="Enviar carpeta a Android",AllowMultiple=false });
            if (picked.Count>0 && picked[0].TryGetLocalPath() is { } path) paths.Add(path);
        }
        else
        {
            var picked=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title="Enviar archivos a Android",AllowMultiple=true });
            paths.AddRange(picked.Select(f=>f.TryGetLocalPath()).OfType<string>());
        }
        if (paths.Count==0) return;
        using var stop=new CancellationTokenSource(); _veTransfer=stop; RefreshFunctionalVisionState();
        try { foreach (string path in paths) await runtime.Files.SendAsync(path,stop.Token); }
        catch (OperationCanceledException) { _veFiles.Text="Envío cancelado."; }
        catch (Exception ex) { _veFiles.Text="No se pudo enviar: "+ex.Message; }
        finally { _veTransfer=null; RefreshFunctionalVisionState(); }
    }
}
