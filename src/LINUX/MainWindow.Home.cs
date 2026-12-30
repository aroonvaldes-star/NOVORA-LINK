using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private readonly TextBlock _homeDeviceName = new() { Text = "Sin dispositivo" };
    private readonly TextBlock _homeConnectionStatus = new() { Text = "Desconectado" };
    private readonly Button _homeVisionButton = new() { Content = "Abrir VisionEngine" };
    private readonly ComboBox _linkRouteSelector = new()
    {
        ItemsSource = new[] { "Automático (USB → Wi-Fi → Datos)", "USB · cable", "LAN · Wi-Fi", "Datos móviles · Relay" },
        SelectedIndex = 0,
        MinWidth = 210,
        Height = 38
    };

    private Avalonia.Controls.Control BuildHomePage()
    {
        InitializeLinkSessionVE();
        var content = PageContent();

        var connection = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        var information = new StackPanel();
        information.Children.Add(Label("CONEXIÓN DEL TELÉFONO", "BlueBrush", 12, true, new Thickness(0, 0, 0, 6)));
        information.Children.Add(SectionTitle("Conecta tu teléfono"));
        information.Children.Add(Caption("Conecta por USB o Wi-Fi y abre la pantalla del teléfono.", new Thickness(0, 6, 0, 10)));
        var pillContent = new StackPanel { Orientation = Orientation.Horizontal };
        pillContent.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brush("GreenBrush"), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        _homeConnectionStatus.FontSize = 13; _homeConnectionStatus.Foreground = Brush("TextBrush");
        pillContent.Children.Add(_homeConnectionStatus);
        information.Children.Add(new Border
        {
            Background = Brush("PanelBrush2"), BorderBrush = Brush("BorderBrush"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 5), HorizontalAlignment = HorizontalAlignment.Left, Child = pillContent
        });
        var device = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        device.Children.Add(Caption("Dispositivo:"));
        _homeDeviceName.Foreground = Brush("BlueBrush"); _homeDeviceName.FontWeight = FontWeight.SemiBold;
        _homeDeviceName.Margin = new Thickness(7, 0, 0, 0);
        device.Children.Add(_homeDeviceName);
        information.Children.Add(device);
        _homeNextStep.Text = "Paso 1 de 4 · Conecta el cable USB o abre LINK Control en la misma Wi-Fi.";
        _homeNextStep.Foreground = Brush("MutedBrush");
        _homeNextStep.FontSize = 12;
        _homeNextStep.TextWrapping = TextWrapping.Wrap;
        _homeNextStep.Margin = new Thickness(0, 8, 0, 0);
        information.Children.Add(_homeNextStep);
        connection.Children.Add(information);

        StylePrimaryButton(_homeScreenButton); _homeScreenButton.MinWidth = 150; _homeScreenButton.Height = 40;
        _homeScreenButton.HorizontalAlignment = HorizontalAlignment.Left;
        _homeScreenButton.Margin = new Thickness(0, 12, 0, 0);
        _homeScreenButton.Click += async (_, _) => await ToggleHomeVisionAsync();
        Grid.SetRow(_homeScreenButton, 1);
        connection.Children.Add(_homeScreenButton);
        var connectionCard = Card(connection);
        connectionCard.Margin = new Thickness(0);

        // La preparación/conexión de LinkEngine vive en Home; la página LinkEngine
        // conserva el estado técnico y las mediciones de la sesión.
        var linkConnect = new StackPanel { Spacing = 8 };
        linkConnect.Children.Add(Label("CONECTAR LINKENGINE", "BlueBrush", 12, true, new Thickness(0, 0, 0, 2)));
        linkConnect.Children.Add(SectionTitle("Prepara la ruta de esta sesión"));
        var homeLinkStatus = Caption("", new Thickness(0, 0, 0, 2));
        homeLinkStatus.Bind(TextBlock.TextProperty, new Binding(nameof(TextBlock.Text)) { Source = _linkPageMessage });
        linkConnect.Children.Add(homeLinkStatus);
        linkConnect.Children.Add(Caption("Conecta por USB, Wi-Fi o Datos móviles · Relay, prepara la ruta y acepta el permiso en el teléfono.", new Thickness(0, 0, 0, 6)));
        _linkPrepareButton.IsEnabled = true; _linkPrepareButton.Height = 38; _linkPrepareButton.MinWidth = 170;
        StylePrimaryButton(_linkPrepareButton);
        _linkPrepareButton.Click += (_, _) => _ = OpenConnectionSetupAsync(_linkRouteSelector.SelectedIndex switch
        {
            1 => "USB",
            2 => "LAN",
            3 => "MOBILE",
            _ => "AUTO"
        });
        var linkActions = new WrapPanel { ItemHeight = 40 };
        _linkRouteSelector.Margin = new Thickness(0, 0, 10, 0);
        linkActions.Children.Add(_linkRouteSelector);
        linkActions.Children.Add(_linkPrepareButton);
        linkConnect.Children.Add(linkActions);
        _linkPairingHint.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        _linkPairingHint.Foreground = Brush("TextBrush");
        _linkPairingHint.Margin = new Thickness(0, 2, 0, 0);
        linkConnect.Children.Add(_linkPairingHint);
        _linkWifiAdbButton.Height = 36;
        _linkWifiAdbButton.Margin = new Thickness(0, 2, 0, 0);
        linkConnect.Children.Add(_linkWifiAdbButton);
        var linkConnectCard = Card(linkConnect);
        linkConnectCard.Margin = new Thickness(0);

        var topRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,14,*"),
            Margin = new Thickness(0, 0, 0, 14)
        };
        topRow.Children.Add(connectionCard);
        Grid.SetColumn(linkConnectCard, 2);
        topRow.Children.Add(linkConnectCard);
        content.Children.Add(topRow);

        var engines = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        _homeVisionButton.Click += (_, _) => ShowPage("VisionEngine");
        engines.Children.Add(HomeEngineCard("VisionEngine", "Transmisión de pantalla y audio", _visionState, _homeVisionButton, 0));
        var link = new Button { Content = "Abrir LinkEngine" }; link.Click += (_, _) => ShowPage("LinkEngine");
        engines.Children.Add(HomeEngineCard("LinkEngine", "Internet y conexión de esta sesión", _linkPageMessage, link, 1));
        var controls = new Button { Content = "Abrir controles" }; controls.Click += (_, _) => ShowPage("ExInEngine");
        engines.Children.Add(HomeEngineCard("ExInEngine", "Mando, entrada y calibración", ExInStatusText, controls, 2));
        content.Children.Add(engines);
        _homeNormalView = ScrollPage(content);
        _homeDynamicView = BuildDynamicModeView();
        _homeNormalView.IsVisible = !_dynamicMode;
        _homeDynamicView.IsVisible = _dynamicMode;
        return new Grid
        {
            Children = { _homeNormalView, _homeDynamicView }
        };
    }

    private Border HomeEngineCard(string title,string caption,TextBlock state,Button action,int column)
    {
        var layout = new Grid { RowDefinitions=new RowDefinitions("Auto,Auto,Auto,*,Auto") };
        var icon=EngineIcon(title); icon.Width=52; icon.Height=52; icon.HorizontalAlignment=HorizontalAlignment.Left; icon.Margin=new Thickness(0,0,0,16);
        layout.Children.Add(icon);
        var heading=SectionTitle(title); Grid.SetRow(heading,1); layout.Children.Add(heading);
        var description=Caption(caption,new Thickness(0,8,0,12)); Grid.SetRow(description,2); layout.Children.Add(description);
        var status=Caption("",new Thickness(0,0,0,20)); status.Bind(TextBlock.TextProperty,new Binding(nameof(TextBlock.Text)) { Source=state });
        Grid.SetRow(status,3); layout.Children.Add(status);
        StylePrimaryButton(action); action.FontSize=14; action.HorizontalAlignment=HorizontalAlignment.Stretch;
        Grid.SetRow(action,4); layout.Children.Add(action);
        var card=Card(layout); card.Margin=new Thickness(0,0,column<2?12:0,0); Grid.SetColumn(card,column);
        return card;
    }

    private async Task ToggleHomeVisionAsync()
    {
        try
        {
            if (_host.HasVisionSession || _host.VisionRequested) await _host.StopVisionAsync();
            else _host.RequestVision();
        }
        catch (Exception ex)
        { SetMessage(ex.Message,"DangerForegroundBrush"); }
        finally
        {
            UpdateVisionState();
            UpdateDeviceStatus();
        }
    }
}
