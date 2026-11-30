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

        // Fila superior (2 columnas): CONEXIÓN + MEDICIONES EN VIVO
        var status = new StackPanel();
        status.Children.Add(Label("CONEXIÓN", "BlueBrush", 11, true));
        status.Children.Add(SectionTitle("Conexión"));
        _linkPageMessage.Foreground = Brush("BlueBrush"); _linkPageMessage.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        _linkPageMessage.TextWrapping = Avalonia.Media.TextWrapping.Wrap; _linkPageMessage.Margin = new Thickness(0, 6, 0, 10);
        status.Children.Add(_linkPageMessage);
        status.Children.Add(StatusGrid(("Estado de LE", _linkPageState), ("Teléfono", _deviceStatus),
            ("Enlace activo", _linkMessage), ("Reconexión", _linkRecoveryStatus)));
        _linkTechnicalStatus.Text = "USB CONTROL/DATA: 27183/27184 · LAN: DATA TLS y relay local.";
        _linkTechnicalStatus.Foreground = Brush("MutedBrush"); _linkTechnicalStatus.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _linkTechnicalStatus.IsVisible = false; _linkTechnicalStatus.Margin = new Thickness(0, 8, 0, 0);
        StyleFlatButton(_linkTechnicalButton); _linkTechnicalButton.Height = 36; _linkTechnicalButton.Margin = new Thickness(0, 10, 0, 0);
        _linkTechnicalButton.Click += (_, _) =>
        {
            _linkTechnicalStatus.IsVisible = !_linkTechnicalStatus.IsVisible;
            _linkTechnicalButton.Content = _linkTechnicalStatus.IsVisible ? "OCULTAR DETALLES TÉCNICOS" : "MOSTRAR DETALLES TÉCNICOS";
        };
        status.Children.Add(_linkTechnicalButton); status.Children.Add(_linkTechnicalStatus);
        var statusCard = Card(status); statusCard.Margin = new Thickness(0);

        var measurements = new StackPanel { Spacing = 6 };
        measurements.Children.Add(Label("MEDICIONES EN VIVO", "BlueBrush", 11, true));
        measurements.Children.Add(SectionTitle("Mediciones técnicas de esta sesión"));
        measurements.Children.Add(Caption("Valores en vivo y pruebas recibidas por este enlace; se reinician al cambiar o detener la sesión."));
        measurements.Children.Add(_linkTrafficStatus);
        measurements.Children.Add(_linkInternetStatus);
        measurements.Children.Add(_linkTunnelStatus);
        var measurementsCard = Card(measurements); measurementsCard.Margin = new Thickness(0);

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*"), Margin = new Thickness(0, 0, 0, 14) };
        topRow.Children.Add(statusCard);
        Grid.SetColumn(measurementsCard, 2);
        topRow.Children.Add(measurementsCard);
        content.Children.Add(topRow);

        // Fila inferior (2 columnas): MEDICIONES DE ESTA SESIÓN + AJUSTES TÉCNICOS · RED EXPERIMENTAL
        var tests = new StackPanel { Spacing = 6 };
        tests.Children.Add(Label("EXPANDER", "BlueBrush", 11, true));
        tests.Children.Add(SectionTitle("Mediciones de esta sesión"));
        tests.Children.Add(Caption("Tráfico y pruebas de esta sesión. El relay mide el tráfico; las pruebas se muestran por separado."));
        foreach (var button in new[] { _linkInternetTestButton, _linkTunnelTestButton, _linkTrafficButton })
        { StyleFlatButton(button); button.Height = 36; tests.Children.Add(button); }
        StylePrimaryButton(_linkInternetTestButton);
        tests.Children.Add(_linkExportButton);
        var testsCard = Card(tests); testsCard.Margin = new Thickness(0);

        var experimental = new StackPanel { Spacing = 6 };
        experimental.Children.Add(Label("EXPANDER", "BlueBrush", 11, true));
        experimental.Children.Add(SectionTitle("Ajustes técnicos · red experimental (LE / VE / Archivos)"));
        experimental.Children.Add(Caption("Límites explícitos de esta sesión. Sin una configuración activa, NOVORA conserva su comportamiento normal."));
        experimental.Children.Add(new CheckBox { Content = "Habilitar red experimental en esta sesión", IsEnabled = false });
        experimental.Children.Add(new CheckBox { Content = "Adaptar límites con telemetría", IsEnabled = false });
        experimental.Children.Add(Caption("Experimental: no disponible en Linux."));
        var expCard = Card(experimental); expCard.Margin = new Thickness(0);

        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        bottomRow.Children.Add(testsCard);
        Grid.SetColumn(expCard, 2);
        bottomRow.Children.Add(expCard);
        content.Children.Add(bottomRow);
        return ScrollPage(content);
    }
}
