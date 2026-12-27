using System.Diagnostics;

namespace NOVORA.Linux;

/// <summary>
/// Reproduce la introducción oficial de NOVORA-LINK (Assets/NLAssetPDI2T.mp4) una sola vez antes de abrir MainWindow.
/// </summary>
internal static class StartupWindow
{
    private static readonly TimeSpan PlaybackSafetyTimeout = TimeSpan.FromSeconds(10);
    private static int _played;

    public static async Task PlayIntroAsync()
    {
        if (Interlocked.Exchange(ref _played, 1) != 0) return;

        string videoPath = LinuxTheme.GetAssetPath("NLAssetPDI2T.mp4");
        if (!File.Exists(videoPath)) return;

        using var process = StartPlayer(videoPath);
        if (process is null) return;

        using var cts = new CancellationTokenSource(PlaybackSafetyTimeout);
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }
    }

    private static Process? StartPlayer(string videoPath)
    {
        try
        {
            var psi = new ProcessStartInfo("ffplay")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-autoexit");
            psi.ArgumentList.Add("-noborder");
            psi.ArgumentList.Add("-x");
            psi.ArgumentList.Add("920");
            psi.ArgumentList.Add("-y");
            psi.ArgumentList.Add("560");
            psi.ArgumentList.Add("-window_title");
            psi.ArgumentList.Add("NOVORA-LINK");
            psi.ArgumentList.Add("-loglevel");
            psi.ArgumentList.Add("quiet");
            psi.ArgumentList.Add(videoPath);
            return Process.Start(psi);
        }
        catch
        {
            return null;
        }
    }
}
