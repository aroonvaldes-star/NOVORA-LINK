using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private Avalonia.Controls.Control BuildSettingsPage()
    {
        var content = PageContent();
        _themeSelector.ItemsSource = new[] { "Claro · Light", "Oscuro · Dark" };
        _themeSelector.SelectedIndex = LinuxTheme.IsDark ? 1 : 0;
        _themeSelector.SelectionChanged += ThemeSelectionChanged;

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*") };

        var updates = new StackPanel { Spacing = 8 };
        updates.Children.Add(Label("VERSIONES", "BlueBrush", 11, true));
        updates.Children.Add(SectionTitle("Actualizaciones"));
        updates.Children.Add(Caption($"Comprobar última versión en GitHub y APK LINK Control ({PlatformRuntime.PlatformName})."));
        StylePrimaryButton(_checkPcUpdateButton); StyleFlatButton(_checkAndroidUpdateButton);
        updates.Children.Add(ActionRow(new Thickness(0, 10, 0, 0), _checkPcUpdateButton, _checkAndroidUpdateButton));
        StyleFlatButton(_openPerformanceButton);
        _openPerformanceButton.Content = "Sistema Android · Rendimiento";
        _openPerformanceButton.Click += (_, _) => ShowPage("Rendimiento");
        updates.Children.Add(_openPerformanceButton);
        var updatesCard = Card(updates);
        updatesCard.Margin = new Thickness(0);
        columns.Children.Add(updatesCard);

        var android = new StackPanel { Spacing = 8 };
        android.Children.Add(Label("COMPANION", "BlueBrush", 11, true));
        android.Children.Add(SectionTitle("App Android (LINK Control)"));
        android.Children.Add(Caption("LinkControl.apk · Código QR oficial y enlace de descarga."));
        var qr = FlatButton("Mostrar QR"); qr.IsEnabled = false; StylePrimaryButton(qr);
        var link = FlatButton("Copiar enlace directo"); link.IsEnabled = false;
        android.Children.Add(ActionRow(new Thickness(0, 10, 0, 0), qr, link));
        var androidCard = Card(android);
        androidCard.Margin = new Thickness(0);
        Grid.SetColumn(androidCard, 2);
        columns.Children.Add(androidCard);

        var manuals = new StackPanel { Spacing = 8 };
        manuals.Children.Add(Label("AYUDA", "BlueBrush", 11, true));
        manuals.Children.Add(SectionTitle("Manuales y udev"));
        manuals.Children.Add(Caption("Guías USB/LAN, reglas 99-novora-android.rules y manual de usuario (ES / EN)."));
        StylePrimaryButton(_manualEsButton); StylePrimaryButton(_manualEnButton);
        manuals.Children.Add(ActionRow(new Thickness(0, 10, 0, 0), _manualEsButton, _manualEnButton));
        var manualCard = Card(manuals);
        manualCard.Margin = new Thickness(0);
        Grid.SetColumn(manualCard, 4);
        columns.Children.Add(manualCard);

        content.Children.Add(columns);
        return ScrollPage(content);
    }

    private static WrapPanel ActionRow(Thickness margin,params Button[] buttons)
    {
        var row=new WrapPanel { Margin=margin };
        foreach(var button in buttons) { button.Margin=new Thickness(0,0,12,12); row.Children.Add(button); }
        return row;
    }

    private Avalonia.Controls.Control BuildPerformancePage()
    {
        var content=PageContent();
        AddPageHeading(content,"","Sistema Android","Rendimiento y salud del teléfono.");
        var grid=new Grid { ColumnDefinitions=new ColumnDefinitions("190,14,*") };
        var battery=new StackPanel { HorizontalAlignment=HorizontalAlignment.Center };
        var heading=SectionTitle("Batería"); heading.HorizontalAlignment=HorizontalAlignment.Center; battery.Children.Add(heading);
        battery.Children.Add(new ProgressBar
        {
            Minimum=0,Maximum=100,Value=0,Width=54,Height=120,Orientation=Orientation.Vertical,
            Margin=new Thickness(0,14,0,8),Foreground=Brush("GreenBrush"),Background=Brush("BatteryTrackBrush")
        });
        var percentage=Label("--","TextBrush",20,true); percentage.HorizontalAlignment=HorizontalAlignment.Center; battery.Children.Add(percentage);
        grid.Children.Add(Card(battery));
        var metrics=new StackPanel();
        foreach(string name in new[]{"CPU","RAM","Temperatura"})
        {
            metrics.Children.Add(SectionTitle(name));
            var value=Label("--",name=="RAM"?"TextBrush":name=="CPU"?"BlueBrush":"CyanBrush",name=="RAM"?16:18,true);
            value.HorizontalAlignment=HorizontalAlignment.Right; metrics.Children.Add(value);
            metrics.Children.Add(new ProgressBar { Minimum=0,Maximum=100,Value=0,Height=8,Margin=new Thickness(0,4,0,name=="Temperatura"?0:14),Foreground=Brush("BlueBrush"),Background=Brush("TrackBrush") });
        }
        var metricsCard=Card(metrics); Grid.SetColumn(metricsCard,2); grid.Children.Add(metricsCard); content.Children.Add(grid);
        var optimization=new Grid { ColumnDefinitions=new ColumnDefinitions("*,220") };
        optimization.Children.Add(new StackPanel { Spacing=6,Children={SectionTitle("Optimización segura del dispositivo"),Caption($"La consulta y optimización del dispositivo todavía no están integradas en {PlatformRuntime.PlatformName}.")} });
        var optimize=FlatButton("OPTIMIZAR AHORA"); StylePrimaryButton(optimize); optimize.IsEnabled=false;
        Grid.SetColumn(optimize,1); optimization.Children.Add(optimize);
        var card=Card(optimization); card.Margin=new Thickness(0,14,0,0); content.Children.Add(card);
        return ScrollPage(content);
    }
}
