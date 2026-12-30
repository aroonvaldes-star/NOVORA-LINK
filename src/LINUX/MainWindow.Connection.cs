using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NOVORA.Linux.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private Window? _connectionWindow;
    private StackPanel? _connectionPanel;
    private StackPanel? _usbSetupPanel;
    private StackPanel? _lanSetupPanel;
    private TextBlock? _lanSetupTitle;
    private TextBlock? _lanSetupCaption;
    private async Task OpenConnectionSetupAsync(string transport)
    {
        try
        {
            if (transport == "AUTO")
            {
                IReadOnlyList<AdbDevice> devices = Array.Empty<AdbDevice>();
                try { devices = await _host.GetAdbDevicesAsync(CancellationToken.None); } catch { }
                if (devices.Any(device => device.IsUsb && device.State == "device"))
                {
                    transport = "USB";
                    SetMessage("Automático: teléfono USB detectado.");
                }
                else if (LinuxControlHost.GetLanCandidates().Count > 0)
                {
                    transport = "LAN";
                    SetMessage("Automático: sin USB, preparando ruta LAN / Wi-Fi.");
                }
                else
                {
                    transport = "MOBILE";
                    SetMessage("Automático: sin USB ni Wi-Fi local, preparando Datos móviles · Relay.");
                }
            }
            bool isMobile = transport == "MOBILE";
            // LinuxControlHost only supports "USB" and "LAN" (Relay runs over the LAN control server).
            _host.SelectTransport(isMobile ? "LAN" : transport);
            if (_connectionPanel is null) BuildConnectionSetup();
            _usbSetupPanel!.IsVisible = transport == "USB";
            _lanSetupPanel!.IsVisible = transport is "LAN" or "MOBILE";
            if (_lanSetupTitle is not null && _lanSetupCaption is not null)
            {
                _lanSetupTitle.Text = isMobile ? "Por Datos móviles · Relay" : "Por LAN / Wi-Fi";
                _lanSetupCaption.Text = isMobile
                    ? "Conecta el teléfono por datos móviles (4G/5G) mediante el Relay seguro de NOVORA, compara la huella e ingresa el código."
                    : "Conecta ambos al mismo Wi-Fi, compara la huella e ingresa el código.";
            }
            if (isMobile)
            {
                SetMessage("Datos móviles · Relay: inicia el servicio y empareja LINK Control con el código seguro.");
            }
            if(_connectionWindow is null)
            {
                var dialog=new Window
                {
                    Title="Tipo de conexión · NOVORA-LINK",Width=700,Height=570,MinWidth=570,MinHeight=420,
                    Icon=LinuxTheme.AppIcon,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    FontFamily=FontFamily,FontSize=15,
                    Content=new ScrollViewer
                    {
                        Content=_connectionPanel,Margin=new Thickness(22),
                        HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                    }
                };
                dialog.Bind(BackgroundProperty,new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("WindowBrush"));
                dialog.Closed += (_,_)=>
                {
                    // Detach the shared setup panel so reopening cannot give its controls two parents.
                    if(dialog.Content is ScrollViewer viewer) viewer.Content=null;
                    _connectionWindow=null;
                };
                _connectionWindow=dialog;
                dialog.Show(this);
            }
            else _connectionWindow.Activate();
            if(transport=="USB") await RefreshAdbDevicesAsync();
            else RefreshAddresses();
            UpdateDeviceStatus();
        }
        catch(Exception ex) when(ex is InvalidOperationException or IOException or ArgumentException)
        { SetMessage(ex.Message,"DangerForegroundBrush"); }
    }

    private void BuildConnectionSetup()
    {
        _connectionPanel=new StackPanel { Spacing=14 };
        _connectionPanel.Children.Add(SectionTitle("Tipo de conexión"));
        _usbSetupPanel=new StackPanel { Spacing=12 };
        _usbSetupPanel.Children.Add(SectionTitle("Por USB"));
        _usbSetupPanel.Children.Add(Caption("Conecta el cable y acepta la depuración USB en tu teléfono."));
        _usbSetupPanel.Children.Add(BuildAdbControls());
        _usbSetupPanel.Children.Add(_adbRefreshButton);
        _usbSetupPanel.Children.Add(_adbStatus);
        _lanSetupPanel=new StackPanel { Spacing=12 };
        _lanSetupTitle = SectionTitle("Por LAN / Wi-Fi");
        _lanSetupCaption = Caption("Conecta ambos al mismo Wi-Fi, compara la huella e ingresa el código.");
        _lanSetupPanel.Children.Add(_lanSetupTitle);
        _lanSetupPanel.Children.Add(_lanSetupCaption);
        _lanSetupPanel.Children.Add(BuildNetworkControls());
        _lanSetupPanel.Children.Add(_settingsHostStatus);
        _lanSetupPanel.Children.Add(BuildPairingPanel());
        _connectionPanel.Children.Add(_usbSetupPanel);
        _connectionPanel.Children.Add(_lanSetupPanel);
        var status=Caption("");
        status.Bind(TextBlock.TextProperty,new Avalonia.Data.Binding(nameof(TextBlock.Text)) { Source=_deviceStatus });
        _connectionPanel.Children.Add(status);
        _connectionPanel.Children.Add(SectionTitle("Teléfonos con acceso recordado"));
        _connectionPanel.Children.Add(Caption("Puedes revocar el acceso de un dispositivo guardado en esta PC."));
        _connectionPanel.Children.Add(BuildTrustedDevicesPanel());
    }

    private void UpdateHomeConnection()
    {
        string? route=_host.SelectedTransport;
        bool authorized=route=="USB" ? _host.IsUsbAuthorized : route=="LAN" && _host.IsLanAuthorized;
        // Dynamic connectivity: show the phone state; USB/LAN is only a technical detail.
        _homeConnectionStatus.Text=_host.ConnectionSummary;
        _homeDeviceName.Text=authorized
            ? route=="USB" ? _adbDevices.ItemsSource?.OfType<AdbDevice>().FirstOrDefault(d=>d.Serial==_host.UsbSerial)?.Model ?? _host.UsbSerial ?? "Android" : "Android · LAN"
            : "Sin dispositivo";
        bool capturing=_host.HasVisionSession || _host.VisionRequested;
        _homeScreenButton.Content=capturing ? "DETENER PANTALLA" : "VER PANTALLA";
        _homeNextStep.Text=!authorized ? "Paso 1 de 4 · Conecta el cable USB o abre LINK Control en la misma Wi-Fi; NOVORA se conecta solo." :
            _host.VisionRequested ? "Paso 2 de 4 · Autoriza la captura de pantalla en el teléfono." :
            !_host.HasVisionSession ? "Paso 3 de 4 · Abre VisionEngine con VER PANTALLA." :
            _host.LinkState!="Connected" ? "Paso 4 de 4 · Inicia LinkEngine solo si necesitas Internet o datos." :
            "Sesión lista · VisionEngine y LinkEngine están activos.";
    }
}
