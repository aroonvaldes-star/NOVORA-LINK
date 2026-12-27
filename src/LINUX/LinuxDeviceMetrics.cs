using System.Globalization;
using System.Text.RegularExpressions;
using NOVORA.Linux.Control;

namespace NOVORA.Linux;

internal sealed record LinuxDeviceMetricsSnapshot(
    double CpuPercent,
    double RamPercent,
    int BatteryPercent,
    bool IsCharging,
    double TemperatureC,
    int TemperaturePercent);

internal static class LinuxDeviceMetrics
{
    public static async Task<LinuxDeviceMetricsSnapshot?> TryGetAsync(
        AdbBridge adb,
        string serial,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(serial))
            return null;

        AdbBridge.AdbCommandResult result = await adb.ExecuteForDeviceAsync(
            serial,
            [
                "shell",
                "printf '%s\\n' " +
                "\"$(grep -m1 'MemTotal:' /proc/meminfo)\" " +
                "\"$(grep -m1 'MemAvailable:' /proc/meminfo)\" " +
                "\"$(dumpsys battery | grep -E 'level:|temperature:|status:|AC powered:|USB powered:|Wireless powered:')\"; " +
                "echo '__NOVORA_CPU__'; " +
                "top -n 1 -b 2>/dev/null | head -n 6"
            ],
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.Output))
            return null;

        string text = result.Output;
        long totalKb = ParseKb(text, @"MemTotal:\s*(\d+)\s*kB");
        long availKb = ParseKb(text, @"MemAvailable:\s*(\d+)\s*kB");
        double ramPercent = totalKb > 0
            ? Math.Clamp((totalKb - availKb) * 100.0 / totalKb, 0, 100)
            : 0;

        int batteryPercent = Math.Clamp(ParseInt(text, @"level:\s*(\d+)"), 0, 100);
        bool isCharging =
            text.Contains("AC powered: true", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("USB powered: true", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Wireless powered: true", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(text, @"status:\s*2\b");

        double tempRaw = ParseDouble(text, @"temperature:\s*(\d+(?:\.\d+)?)");
        double tempC = tempRaw / 10.0;
        // Scale 20°C..60°C -> 0..100% thermal load indicator alongside °C.
        int tempPercent = (int)Math.Clamp(Math.Round((tempC - 20.0) * 100.0 / 40.0), 0, 100);

        double cpuPercent = ParseCpuPercent(text);

        return new LinuxDeviceMetricsSnapshot(
            cpuPercent,
            ramPercent,
            batteryPercent,
            isCharging,
            tempC,
            tempPercent);
    }

    private static long ParseKb(string text, string pattern)
    {
        Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value)
            ? value : 0;
    }

    private static int ParseInt(string text, string pattern)
    {
        Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value : 0;
    }

    private static double ParseDouble(string text, string pattern)
    {
        Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value : 0;
    }

    private static double ParseCpuPercent(string text)
    {
        int marker = text.IndexOf("__NOVORA_CPU__", StringComparison.Ordinal);
        string section = marker >= 0 ? text[(marker + "__NOVORA_CPU__".Length)..] : text;

        // Toybox/procps top summary lines: "400%cpu  42%user  0%nice  28%sys  330%idle"
        Match totalCpu = Regex.Match(section, @"(\d+(?:\.\d+)?)%cpu", RegexOptions.IgnoreCase);
        Match idleCpu = Regex.Match(section, @"(\d+(?:\.\d+)?)%idle", RegexOptions.IgnoreCase);
        if (totalCpu.Success && idleCpu.Success &&
            double.TryParse(totalCpu.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double total) &&
            double.TryParse(idleCpu.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double idle) &&
            total > 0)
        {
            return Math.Clamp((total - idle) * 100.0 / total, 0, 100);
        }

        // Standard top "%Cpu(s): ... 85.2 id"
        Match idMatch = Regex.Match(section, @"(\d+(?:\.\d+)?)\s*%?\s*id\b", RegexOptions.IgnoreCase);
        if (idMatch.Success &&
            double.TryParse(idMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double id))
        {
            return Math.Clamp(100.0 - id, 0, 100);
        }

        return 0;
    }
}
