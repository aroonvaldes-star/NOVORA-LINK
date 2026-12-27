using NOVORA.ExInEngine;
using System.Text.Json;

namespace NOVORA.Linux.ExIn;

/// <summary>
/// The ExIn values Windows keeps in NLServiceNovoraSettings (ExInEnabled,
/// sensitivities, ExInInputMode, vibration and rear paddle mappings), stored next to the Linux trust store.
/// </summary>
internal sealed record LinuxExInSettings(
    bool Enabled = true,
    int PointerSensitivity = 20,
    int UiMouseSensitivity = 20,
    int GameStickSensitivity = 85,
    int GameTriggerSensitivity = 100,
    string InputMode = "Game",
    bool VibrationEnabled = true,
    int VibrationIntensity = 100,
    string PaddleP1 = "None",
    string PaddleP2 = "None",
    string PaddleP3 = "None",
    string PaddleP4 = "None")
{
    private const long MaxSettingsFileBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static LinuxExInSettings Default { get; } = new();

    public static string FilePath =>
        Path.Combine(PlatformRuntime.GetConfigDirectory(), "exin.json");

    public static string NormalizeInputMode(string? mode) =>
        string.Equals(mode?.Trim(), "Ui", StringComparison.OrdinalIgnoreCase)
            ? "Ui"
            : "Game";

    public static string NormalizePaddleName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "None";
        string trimmed = value.Trim();
        return Enum.TryParse<ExInButtons>(trimmed, ignoreCase: true, out ExInButtons button) &&
               ExInPaddleMappings.IsAssignableVE(button)
            ? button.ToString()
            : "None";
    }

    public ExInPaddleMappings ToPaddleMappings() => new(
        ParsePaddleButton(PaddleP1),
        ParsePaddleButton(PaddleP2),
        ParsePaddleButton(PaddleP3),
        ParsePaddleButton(PaddleP4));

    public LinuxExInSettings WithPaddleMappings(ExInPaddleMappings mappings)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        return this with
        {
            PaddleP1 = NormalizePaddleName(mappings.P1.ToString()),
            PaddleP2 = NormalizePaddleName(mappings.P2.ToString()),
            PaddleP3 = NormalizePaddleName(mappings.P3.ToString()),
            PaddleP4 = NormalizePaddleName(mappings.P4.ToString())
        };
    }

    private static ExInButtons ParsePaddleButton(string? value)
        => Enum.TryParse<ExInButtons>(value?.Trim(), ignoreCase: true, out ExInButtons button) &&
           ExInPaddleMappings.IsAssignableVE(button)
            ? button
            : ExInButtons.None;

    public static LinuxExInSettings Load(string? path = null)
    {
        path ??= FilePath;
        string backupPath = path + ".bak";
        if (!File.Exists(path))
        {
            return TryReadSettingsFile(backupPath, out LinuxExInSettings? recovered)
                ? recovered!
                : Default;
        }

        if (TryReadSettingsFile(path, out LinuxExInSettings? settings))
            return settings!;

        TryCopyBestEffort(path, path + ".corrupt");

        if (TryReadSettingsFile(backupPath, out LinuxExInSettings? backup))
            return backup!;

        return Default;
    }

    public void Save(string? path = null)
    {
        path ??= FilePath;
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        LinuxExInSettings normalized = Normalize();
        string temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, normalized, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(fullPath))
            {
                bool existingValid = TryReadSettingsFile(fullPath, out _);
                TryCopyBestEffort(fullPath, existingValid ? fullPath + ".bak" : fullPath + ".corrupt");
            }

            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            catch { }
        }
    }

    private LinuxExInSettings Normalize() => this with
    {
        PointerSensitivity = Math.Clamp(PointerSensitivity, 5, 40),
        UiMouseSensitivity = UiMouseSensitivity <= 0 ? 20 : Math.Clamp(UiMouseSensitivity, 5, 40),
        GameStickSensitivity = Math.Clamp(GameStickSensitivity, 25, 150),
        GameTriggerSensitivity = GameTriggerSensitivity <= 0 ? 100 : Math.Clamp(GameTriggerSensitivity, 25, 200),
        InputMode = NormalizeInputMode(InputMode),
        VibrationIntensity = Math.Clamp(VibrationIntensity, 0, 100),
        PaddleP1 = NormalizePaddleName(PaddleP1),
        PaddleP2 = NormalizePaddleName(PaddleP2),
        PaddleP3 = NormalizePaddleName(PaddleP3),
        PaddleP4 = NormalizePaddleName(PaddleP4)
    };

    private static bool TryReadSettingsFile(string path, out LinuxExInSettings? settings)
    {
        settings = null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxSettingsFileBytes)
                return false;

            LinuxExInSettings? parsed = JsonSerializer.Deserialize<LinuxExInSettings>(File.ReadAllText(path), JsonOptions);
            if (parsed is null)
                return false;

            settings = parsed.Normalize();
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    private static void TryCopyBestEffort(string sourcePath, string destinationPath)
    {
        try
        {
            if (File.Exists(sourcePath))
                File.Copy(sourcePath, destinationPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
