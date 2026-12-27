using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using NOVORA.Linux.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private bool _settingsActionsWired;
    private bool _manualsActionsWired;
    private bool _deviceOptimizeRunning;
    private readonly TextBlock _deviceOptimizeStatus = new();
    private readonly Button _deviceOptimizeButton = new() { Content = "OPTIMIZAR DISPOSITIVO" };

    private Avalonia.Controls.Control BuildSettingsPage()
    {
        var content = PageContent();
        _themeSelector.SelectionChanged -= ThemeSelectionChanged;
        _themeSelector.ItemsSource = new[] { "Claro · Light", "Oscuro · Dark" };
        _themeSelector.SelectedIndex = LinuxTheme.IsDark ? 1 : 0;
        _themeSelector.SelectionChanged += ThemeSelectionChanged;

        _languageSelector.SelectionChanged -= LanguageSelectionChanged;
        _languageSelector.ItemsSource = new[] { "Español", "English" };
        _languageSelector.SelectedIndex = NOVORA.Localization.NLLocalization.IsEnglish ? 1 : 0;
        _languageSelector.SelectionChanged += LanguageSelectionChanged;

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*") };

        var updates = new StackPanel { Spacing = 8 };
        updates.Children.Add(Label(NOVORA.Localization.NLLocalization.T("IDIOMA Y VERSIONES", "LANGUAGE & VERSIONS"), "BlueBrush", 11, true));
        updates.Children.Add(SectionTitle(NOVORA.Localization.NLLocalization.T("Idioma / Language", "Language / Idioma")));
        updates.Children.Add(_languageSelector);
        updates.Children.Add(SectionTitle(NOVORA.Localization.NLLocalization.T("Actualizaciones", "Updates")));
        updates.Children.Add(Caption(NOVORA.Localization.NLLocalization.T(
            $"Comprobar última versión en GitHub y APK LINK Control ({PlatformRuntime.PlatformName}).",
            $"Check latest release on GitHub and LINK Control APK ({PlatformRuntime.PlatformName}).")));
        StylePrimaryButton(_checkPcUpdateButton); StyleFlatButton(_checkAndroidUpdateButton);
        StylePrimaryButton(_deviceOptimizeButton);
        _deviceOptimizeButton.Content = NOVORA.Localization.NLLocalization.T("OPTIMIZAR DISPOSITIVO", "OPTIMIZE DEVICE");
        _deviceOptimizeButton.HorizontalAlignment = HorizontalAlignment.Left;
        _deviceOptimizeButton.Margin = new Thickness(0, 6, 0, 0);
        if (string.IsNullOrWhiteSpace(_deviceOptimizeStatus.Text))
        {
            _deviceOptimizeStatus.Text = NOVORA.Localization.NLLocalization.T(
                "Lista para optimizar el dispositivo Android conectado cuando tú lo solicites.",
                "Ready to optimize the connected Android device when requested.");
            _deviceOptimizeStatus.Foreground = Brush("MutedBrush");
            _deviceOptimizeStatus.FontSize = 13;
            _deviceOptimizeStatus.TextWrapping = TextWrapping.Wrap;
        }
        if (!_settingsActionsWired)
        {
            _settingsActionsWired = true;
            _checkPcUpdateButton.Click += (_, _) => OpenUrl("https://github.com/aroonvaldes-star/NOVORA-LINK/releases/latest");
            _checkAndroidUpdateButton.Click += (_, _) => OpenUrl("https://github.com/aroonvaldes-star/LINK-CONTROL/releases/latest");
            _deviceOptimizeButton.Click += async (_, _) => await OptimizeDeviceFromSettingsAsync();
        }
        updates.Children.Add(ActionRow(new Thickness(0, 10, 0, 0), _checkPcUpdateButton, _checkAndroidUpdateButton));
        updates.Children.Add(SectionTitle(NOVORA.Localization.NLLocalization.T("Optimización segura del dispositivo", "Safe device optimization")));
        updates.Children.Add(_deviceOptimizeStatus);
        updates.Children.Add(_deviceOptimizeButton);
        var updatesCard = Card(updates);
        updatesCard.Margin = new Thickness(0);
        columns.Children.Add(updatesCard);

        var android = new StackPanel { Spacing = 8 };
        android.Children.Add(Label(NOVORA.Localization.NLLocalization.T("COMPANION", "COMPANION"), "BlueBrush", 11, true));
        android.Children.Add(SectionTitle(NOVORA.Localization.NLLocalization.T("App Android (LINK Control)", "Android App (LINK Control)")));
        android.Children.Add(Caption(NOVORA.Localization.NLLocalization.T(
            "LinkControl.apk · Código QR oficial y enlace de descarga.",
            "LinkControl.apk · Official QR code and download link.")));
        var qr = FlatButton(NOVORA.Localization.NLLocalization.T("Mostrar QR", "Show QR")); qr.IsEnabled = false; StylePrimaryButton(qr);
        var link = FlatButton(NOVORA.Localization.NLLocalization.T("Copiar enlace directo", "Copy direct link"));
        link.Click += async (_, _) =>
        {
            const string url = "https://github.com/aroonvaldes-star/LINK-CONTROL/releases/latest";
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(url);
                SetMessage(NOVORA.Localization.NLLocalization.T(
                    "Enlace de LINK Control copiado al portapapeles.",
                    "LINK Control link copied to clipboard."), "#4ade80");
            }
        };
        android.Children.Add(ActionRow(new Thickness(0, 10, 0, 0), qr, link));
        var androidCard = Card(android);
        androidCard.Margin = new Thickness(0);
        Grid.SetColumn(androidCard, 2);
        columns.Children.Add(androidCard);

        var manuals = new StackPanel { Spacing = 8 };
        manuals.Children.Add(Label(NOVORA.Localization.NLLocalization.T("AYUDA", "HELP"), "BlueBrush", 11, true));
        manuals.Children.Add(SectionTitle(NOVORA.Localization.NLLocalization.T("Manuales y udev", "Manuals & udev")));
        manuals.Children.Add(Caption(NOVORA.Localization.NLLocalization.T(
            "Guías USB/LAN, reglas udev y manuales (ES / EN).",
            "USB/LAN guides, udev rules and manuals (ES / EN).")));
        StylePrimaryButton(_manualEsButton); StylePrimaryButton(_manualEnButton);
        if (!_manualsActionsWired)
        {
            _manualsActionsWired = true;
            _manualEsButton.Click += (_, _) => OpenUrl("https://github.com/aroonvaldes-star/NOVORA-LINK#readme");
            _manualEnButton.Click += (_, _) => OpenUrl("https://github.com/aroonvaldes-star/NOVORA-LINK/blob/UNIVERSAL/Readme.md");
        }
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

    private async Task OptimizeDeviceFromSettingsAsync()
    {
        if (_deviceOptimizeRunning) return;
        _deviceOptimizeRunning = true;
        _deviceOptimizeButton.IsEnabled = false;
        _deviceOptimizeButton.Content = NOVORA.Localization.NLLocalization.T("OPTIMIZANDO...", "OPTIMIZING...");
        _deviceOptimizeStatus.Text = NOVORA.Localization.NLLocalization.T(
            "Analizando dispositivo Android conectado...",
            "Checking connected Android device...");
        _deviceOptimizeStatus.Foreground = Brush("MutedBrush");
        try
        {
            var adb = new AdbBridge();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            IReadOnlyList<AdbDevice> devices = await adb.GetDevicesAsync(cts.Token);
            string? serial = null;
            if (!string.IsNullOrWhiteSpace(_host.UsbSerial) &&
                devices.Any(d => string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(d.Serial, _host.UsbSerial, StringComparison.OrdinalIgnoreCase)))
            {
                serial = _host.UsbSerial;
            }
            else
            {
                serial = devices.FirstOrDefault(d =>
                    string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase))?.Serial;
            }

            if (string.IsNullOrWhiteSpace(serial))
            {
                string msg = NOVORA.Localization.NLLocalization.T(
                    "No hay un dispositivo Android conectado por ADB.",
                    "No Android device connected over ADB.");
                _deviceOptimizeStatus.Text = msg;
                _deviceOptimizeStatus.Foreground = Brush("#fbbf24");
                SetMessage(msg, "#fbbf24");
                return;
            }

            int attempted = 0;
            int completed = 0;
            foreach (string[] args in new[]
            {
                new[] { "shell", "sync" },
                new[] { "shell", "am", "idle-maintenance" }
            })
            {
                attempted++;
                AdbBridge.AdbCommandResult result = await adb.ExecuteForDeviceAsync(serial, args, cts.Token);
                if (result.ExitCode == 0)
                    completed++;
            }

            string done = NOVORA.Localization.NLLocalization.T(
                $"Optimización segura completada ({completed}/{attempted} acciones).",
                $"Safe optimization completed ({completed}/{attempted} actions).");
            _deviceOptimizeStatus.Text = done;
            _deviceOptimizeStatus.Foreground = Brush(completed > 0 ? "#4ade80" : "#fbbf24");
            SetMessage(done, completed > 0 ? "#4ade80" : "#fbbf24");
        }
        catch (OperationCanceledException)
        {
            string msg = NOVORA.Localization.NLLocalization.T(
                "Optimización cancelada por tiempo de espera.",
                "Optimization timed out.");
            _deviceOptimizeStatus.Text = msg;
            _deviceOptimizeStatus.Foreground = Brush("#fbbf24");
            SetMessage(msg, "#fbbf24");
        }
        catch (Exception ex)
        {
            string msg = NOVORA.Localization.NLLocalization.T(
                $"Optimización no disponible: {ex.Message}",
                $"Optimization unavailable: {ex.Message}");
            _deviceOptimizeStatus.Text = msg;
            _deviceOptimizeStatus.Foreground = Brush("#f87171");
            SetMessage(msg, "#f87171");
        }
        finally
        {
            _deviceOptimizeRunning = false;
            _deviceOptimizeButton.Content = NOVORA.Localization.NLLocalization.T("OPTIMIZAR DISPOSITIVO", "OPTIMIZE DEVICE");
            _deviceOptimizeButton.IsEnabled = true;
        }
    }

    private void LanguageSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        string target = _languageSelector.SelectedIndex == 1 ? "en" : "es";
        if (string.Equals(NOVORA.Localization.NLLocalization.CurrentLanguage, target, StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            LinuxTheme.SetLanguage(target);
            RefreshNavigationLabels();
            RebuildSettingsPageForLanguage();
            ShowPage("Configuración");
            SetMessage(NOVORA.Localization.NLLocalization.T("Idioma actualizado a Español.", "Language updated to English."), "#4ade80");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetMessage($"No se pudo guardar el idioma: {ex.Message}", "#fbbf24");
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetMessage($"No se pudo abrir el enlace: {ex.Message}", "#f87171");
        }
    }
}
