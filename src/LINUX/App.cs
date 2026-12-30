using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Themes.Fluent;
using Avalonia.Markup.Xaml.Styling;

namespace NOVORA.Linux;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(PlatformRuntime.AvaresUri(""))
        {
            Source = PlatformRuntime.AvaresUri("WindowsVisualStyles.axaml")
        });
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        try
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
                try
                {
                    await StartupWindow.PlayIntroAsync();
                }
                catch
                {
                    // Si el reproductor no está disponible en el entorno, continuar a MainWindow.
                }

                var window = new MainWindow();
                desktop.MainWindow = window;
                desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
                window.Show();
                // Only the real application connects automatically; UI tests build windows without it.
                VisionEngine.LinuxVisionAcceleration.WarmUpDefaultBackend();
                window.StartAutomaticConnection();
            }

            base.OnFrameworkInitializationCompleted();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[App] OnFrameworkInitializationCompleted error: {ex}");
        }
    }
}
