using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private Avalonia.Controls.Control BuildLinkPage()
    {
        InitializeLinkSessionVE();
        var content = PageContent();

        // Fila superior (2 columnas): CONEXIÓN (con detalles técnicos inline sin botón) + MEDICIONES EN VIVO
        var status = new StackPanel { Spacing = 6 };
        status.Children.Add(Label("CONEXIÓN", "BlueBrush", 11, true));
        status.Children.Add(SectionTitle("Conexión y detalles técnicos"));
        _linkPageMessage.Foreground = Brush("BlueBrush"); _linkPageMessage.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        _linkPageMessage.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        status.Children.Add(_linkPageMessage);
        status.Children.Add(StatusGrid(("Estado de LE", _linkPageState), ("Teléfono", _deviceStatus),
            ("Enlace activo", _linkMessage), ("Reconexión", _linkRecoveryStatus)));
        _linkTechnicalStatus.Text = "Sin sesión activa\nSin transporte activo\nSin cliente conectado\nSin protocolo activo";
        _linkTechnicalStatus.Foreground = Brush("TextBrush");
        _linkTechnicalStatus.FontSize = 12;
        _linkTechnicalStatus.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _linkTechnicalStatus.IsVisible = true;
        var techBox = new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 6, 0, 0),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    Label("DETALLES TÉCNICOS DE SESIÓN", "BlueBrush", 10, true),
                    _linkTechnicalStatus
                }
            }
        };
        status.Children.Add(techBox);
        var statusCard = Card(status); statusCard.Margin = new Thickness(0);

        var measurements = new StackPanel { Spacing = 8 };
        var measureHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        measureHeader.Children.Add(Label("TELEMETRÍA EN VIVO", "BlueBrush", 11, true));
        _linkTelemetryLiveBadge.FontSize = 11;
        _linkTelemetryLiveBadge.FontWeight = Avalonia.Media.FontWeight.Bold;
        Grid.SetColumn(_linkTelemetryLiveBadge, 1);
        measureHeader.Children.Add(_linkTelemetryLiveBadge);
        measurements.Children.Add(measureHeader);
        measurements.Children.Add(SectionTitle("Mediciones dinámicas de esta sesión"));
        measurements.Children.Add(Caption("Telemetría de subida/bajada del relay y pruebas activas por este enlace."));

        var telemetryTiles = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        telemetryTiles.Children.Add(LinkTelemetryTile("TRÁFICO RELAY", _linkRelayLiveValue, _linkRelayLiveSub));
        var inetTile = LinkTelemetryTile("INTERNET LE", _linkInternetLiveValue, _linkInternetLiveSub);
        Grid.SetColumn(inetTile, 2);
        telemetryTiles.Children.Add(inetTile);
        var tunnelTile = LinkTelemetryTile("TÚNEL PC ↔ ANDROID", _linkTunnelLiveValue, _linkTunnelLiveSub);
        Grid.SetColumn(tunnelTile, 4);
        telemetryTiles.Children.Add(tunnelTile);
        measurements.Children.Add(telemetryTiles);

        measurements.Children.Add(_linkTrafficStatus);
        measurements.Children.Add(_linkInternetStatus);
        measurements.Children.Add(_linkTunnelStatus);
        var measurementsCard = Card(measurements); measurementsCard.Margin = new Thickness(0);

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*"), Margin = new Thickness(0, 0, 0, 14) };
        topRow.Children.Add(statusCard);
        Grid.SetColumn(measurementsCard, 2);
        topRow.Children.Add(measurementsCard);
        content.Children.Add(topRow);

        // Fila inferior (2 columnas): PRUEBAS DE ESTA SESIÓN + PREPARAR CANAL / RUTA FUNCIONAL
        var tests = new StackPanel { Spacing = 8 };
        tests.Children.Add(Label("PRUEBAS DE RENDIMIENTO", "BlueBrush", 11, true));
        tests.Children.Add(SectionTitle("Mediciones de esta sesión"));
        tests.Children.Add(Caption("Ejecuta mediciones en el teléfono conectado o exporta el resumen de la sesión actual."));
        foreach (var button in new[] { _linkInternetTestButton, _linkTunnelTestButton, _linkTrafficButton })
        { StyleFlatButton(button); button.Height = 36; tests.Children.Add(button); }
        StylePrimaryButton(_linkInternetTestButton);
        tests.Children.Add(_linkExportButton);
        var testsCard = Card(tests); testsCard.Margin = new Thickness(0);

        var channel = new StackPanel { Spacing = 8 };
        channel.Children.Add(Label("CANAL Y TRANSPORTE", "BlueBrush", 11, true));
        channel.Children.Add(SectionTitle("Preparar el canal de conexión"));
        channel.Children.Add(Caption("Elige la ruta preferida de LinkEngine o configura ADB inalámbrico en esta red."));
        StyleSelector(_linkPageRouteSelector);
        _linkPageRouteSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        channel.Children.Add(_linkPageRouteSelector);
        StylePrimaryButton(_linkPagePrepareButton);
        _linkPagePrepareButton.Height = 36;
        channel.Children.Add(_linkPagePrepareButton);
        _linkPageWifiAdbButton.Height = 36;
        channel.Children.Add(_linkPageWifiAdbButton);
        channel.Children.Add(_linkChannelHint);
        var channelCard = Card(channel); channelCard.Margin = new Thickness(0);

        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        bottomRow.Children.Add(testsCard);
        Grid.SetColumn(channelCard, 2);
        bottomRow.Children.Add(channelCard);
        content.Children.Add(bottomRow);
        return ScrollPage(content);
    }

    private static Border LinkTelemetryTile(string eyebrow, TextBlock headline, TextBlock sub)
    {
        headline.FontSize = 15;
        headline.FontWeight = Avalonia.Media.FontWeight.Bold;
        headline.Foreground = Brush("TextBrush");
        headline.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        sub.FontSize = 11;
        sub.Foreground = Brush("MutedBrush");
        sub.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        return new Border
        {
            Background = Brush("PanelBrush2"),
            BorderBrush = Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Child = new StackPanel
            {
                Spacing = 3,
                Children = { Label(eyebrow, "BlueBrush", 10, true), headline, sub }
            }
        };
    }
}
