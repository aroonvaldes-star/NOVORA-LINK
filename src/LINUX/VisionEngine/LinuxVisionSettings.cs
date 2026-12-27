using System.Text.Json;
using NOVORA.Control;

namespace NOVORA.Linux.VisionEngine;

internal sealed record LinuxCustomVideoProfile(
    string Bitrate = "8M",
    int MaxSize = 1920,
    int Fps = 60,
    bool LowLatency = true,
    bool VSync = false);

internal sealed record LinuxVisionSettings
{
    public string Profile { get; init; } = "Balanced";
    public string Bitrate { get; init; } = "8M";
    public int MaxSize { get; init; } = 1920;
    public int Fps { get; init; } = 60;
    /// <summary>Configuración personalizada guardada por el usuario para el perfil «Personalizado».</summary>
    public LinuxCustomVideoProfile? CustomVideoProfile { get; init; }
    /// <summary>Automático (según perfil/proveedor), Software o Personalizado.</summary>
    public string Acceleration { get; init; } = "Automatic";
    /// <summary>Backend resuelto para el proveedor detectado; no se expone como opción manual.</summary>
    public string HardwareBackend { get; init; } = LinuxVisionAcceleration.DefaultBackend;
    /// <summary>Perfil personalizado opcional definido por el usuario.</summary>
    public NLAccelerationCustomProfile? CustomAcceleration { get; init; }
    public string MonitorName { get; init; } = "";
    public string AudioDeviceName { get; init; } = "";
    public uint MonitorId { get; init; }
    public bool Fullscreen { get; init; }
    public uint AudioDeviceId { get; init; }
    public bool AudioEnabled { get; init; } = true;
    public bool RemoteInput { get; init; } = true;
    public bool LowLatency { get; init; } = true;
    public bool VSync { get; init; }
    public string RecordingDirectory { get; init; } = Path.Combine(UserFolder(Environment.SpecialFolder.MyVideos, PlatformRuntime.DefaultRecordingFolderName), "NOVORA");
    public string ReceiveDirectory { get; init; } = DefaultReceiveDirectory;
    /// <summary>What the phone sends as audio: device playback ("Output") or its microphone ("Microphone").</summary>
    public string AudioSource { get; init; } = LinuxAudioSource.Output;

    /// <summary>Public NOVORA-Files folder on the desktop; received files are sorted into type subfolders here.</summary>
    public static string DefaultReceiveDirectory => Path.Combine(UserFolder(Environment.SpecialFolder.DesktopDirectory, "Desktop"), "NOVORA-Files");

    /// <summary>Folder used before NOVORA-Files became the default; migrated only when still unchanged.</summary>
    internal static string LegacyReceiveDirectory => Path.Combine(UserFolder(Environment.SpecialFolder.UserProfile, ""), "Downloads", "NOVORA");

    /// <summary>
    /// GetFolderPath returns "" on Linux when the folder does not exist yet (fresh profile, CI runner),
    /// which made every default setting invalid. Never verify existence; fall back under $HOME.
    /// </summary>
    private static string UserFolder(Environment.SpecialFolder folder, string homeFallback)
    {
        string path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
        if (!string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path)) return path;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(home) || !Path.IsPathFullyQualified(home)) home = Path.GetTempPath();
        return homeFallback.Length == 0 ? home : Path.Combine(home, homeFallback);
    }
    public static LinuxVisionSettings Default => new();
    public int BitrateBits => ParseBitrate(Bitrate);
    /// <summary>Mobile-data profiles (values match NLControlMobileData: 120 kbit/s·5 fps·480 px and 250 kbit/s·30 fps·720 px).</summary>
    public bool IsMobile => IsMobileProfile(Profile);
    public static bool IsMobileProfile(string profile) => profile is "MobileExtreme" or "MobileEconomy";
    public static readonly string[] MobileBitrates = ["120K", "250K"];
    public static readonly string[] LegacyBitrates = Enumerable.Range(2, 14).Select(n => $"{n}M").ToArray();
    public static readonly string[] AllBitrates = [.. MobileBitrates, .. LegacyBitrates];
    public static readonly int[] MobileFrameRates = [5, 10, 15, 24, 30];
    public static readonly int[] LegacyFrameRates = [15, 24, 30, 45, 60];
    public static readonly int[] AllFrameRates = [5, 10, 15, 24, 30, 45, 60];
    /// <summary>"120K" → 120000 bit/s, "8M" → 8000000 bit/s.</summary>
    public static int ParseBitrate(string bitrate)
    {
        if (string.IsNullOrEmpty(bitrate) || bitrate.Length < 2)
            throw new InvalidDataException("Bitrate no válido.");
        int value = int.Parse(bitrate[..^1], System.Globalization.CultureInfo.InvariantCulture);
        return bitrate[^1] switch
        {
            'K' => checked(value * 1_000),
            'M' => checked(value * 1_000_000),
            _ => throw new InvalidDataException("Bitrate no válido.")
        };
    }
    public static string ProfileId(string value) => value switch
    {
        "Automático" => "Automatic",
        "Competitivo" => "Competitive",
        "Equilibrado" or "Balanceado" => "Balanced",
        "Calidad" => "Quality",
        "Personalizado" => "Custom",
        "Fluidez" or "Smooth" or "Software" or "Móvil extremo" or "MobileExtreme" or "Móvil ahorro" or "MobileEconomy" => "Balanced",
        _ => value
    };
    public static LinuxVisionSettings ForProfile(string profile, LinuxVisionSettings? existing = null)
    {
        string id = ProfileId(profile);
        var savedCustom = existing?.CustomVideoProfile;
        var settings = Default with
        {
            Profile = id,
            HardwareBackend = LinuxVisionAcceleration.DefaultBackend,
            CustomVideoProfile = savedCustom
        };
        settings = id switch
        {
            "Automatic" => settings with { Bitrate = "8M", MaxSize = 1920, Fps = 60, LowLatency = true, VSync = false },
            "Competitive" => settings with { Bitrate = "8M", MaxSize = 1280, Fps = 60, LowLatency = true, VSync = false },
            "Balanced" => settings with { Bitrate = "8M", MaxSize = 1920, Fps = 60, LowLatency = true, VSync = false },
            "Quality" => settings with { Bitrate = "15M", MaxSize = 2160, Fps = 60, LowLatency = false, VSync = true },
            "Custom" => savedCustom is not null
                ? settings with
                {
                    Bitrate = LegacyBitrates.Contains(savedCustom.Bitrate) ? savedCustom.Bitrate : "8M",
                    MaxSize = savedCustom.MaxSize is 480 or 720 or 960 or 1080 or 1280 or 1440 or 1600 or 1920 or 2160 ? savedCustom.MaxSize : 1920,
                    Fps = LegacyFrameRates.Contains(savedCustom.Fps) ? savedCustom.Fps : 60,
                    LowLatency = savedCustom.LowLatency,
                    VSync = savedCustom.VSync
                }
                : settings with { Bitrate = "8M", MaxSize = 1920, Fps = 60, LowLatency = true, VSync = false },
            _ => settings
        };
        settings.Validate();
        return settings;
    }

    public LinuxVisionSettings WithSavedCustomProfile() => this with
    {
        Profile = "Custom",
        CustomVideoProfile = new LinuxCustomVideoProfile(Bitrate, MaxSize, Fps, LowLatency, VSync)
    };

    /// <summary>Opciones visibles para el perfil actual: una o dos.</summary>
    public IReadOnlyList<NLAccelerationChoice> AccelerationOptions => LinuxVisionAcceleration.Options(this);

    public static IReadOnlyList<NLAccelerationChoice> OptionsForProfile(string profile) =>
        LinuxVisionAcceleration.Options(ForProfile(profile));
    public void Validate()
    {
        if (Profile is not ("Automatic" or "Competitive" or "Balanced" or "Quality" or "Custom") ||
            !LegacyBitrates.Contains(Bitrate) ||
            MaxSize is not (480 or 720 or 960 or 1080 or 1280 or 1440 or 1600 or 1920 or 2160) ||
            !LegacyFrameRates.Contains(Fps) ||
            Acceleration is not ("Automatic" or "Software" or "Custom") ||
            (Acceleration == "Custom" && CustomAcceleration is null) ||
            HardwareBackend is not ("software" or "vaapi" or "cuda" or "qsv" or "vulkan" or "videotoolbox" or "NvidiaNvdec" or "amf") ||
            string.IsNullOrWhiteSpace(RecordingDirectory) || !Path.IsPathFullyQualified(RecordingDirectory) ||
            string.IsNullOrWhiteSpace(ReceiveDirectory) || !Path.IsPathFullyQualified(ReceiveDirectory) ||
            !LinuxAudioSource.IsValid(AudioSource))
            throw new InvalidDataException("Los ajustes de VisionEngine no son válidos.");
    }
}

/// <summary>Values match NOVORA.Control.NLControlAudioSource in the shared Windows/Android contract.</summary>
internal static class LinuxAudioSource
{
    public const string Output = "Output";
    public const string Microphone = "Microphone";
    public static bool IsValid(string? value) => value is Output or Microphone;
}

internal sealed class LinuxVisionSettingsStore
{
    private readonly string _path;
    public LinuxVisionSettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(PlatformRuntime.GetConfigDirectory(), "vision.json");
    }
    public LinuxVisionSettings Load()
    {
        if (!File.Exists(_path)) return LinuxVisionSettings.Default;
        var settings = JsonSerializer.Deserialize<LinuxVisionSettings>(File.ReadAllText(_path))
            ?? throw new InvalidDataException("La configuración de VE está vacía.");
        if (!string.IsNullOrWhiteSpace(settings.ReceiveDirectory) && Path.IsPathFullyQualified(settings.ReceiveDirectory) &&
            Path.GetFullPath(settings.ReceiveDirectory) == Path.GetFullPath(LinuxVisionSettings.LegacyReceiveDirectory))
            settings = settings with { ReceiveDirectory = LinuxVisionSettings.DefaultReceiveDirectory };
        // Migración de perfiles eliminados (Smooth, Software, MobileExtreme, MobileEconomy) -> Balanced
        if (settings.Profile is not ("Automatic" or "Competitive" or "Balanced" or "Quality" or "Custom"))
        {
            bool wasSoftware = string.Equals(settings.Profile, "Software", StringComparison.OrdinalIgnoreCase);
            settings = settings with
            {
                Profile = "Balanced",
                Bitrate = LinuxVisionSettings.LegacyBitrates.Contains(settings.Bitrate) ? settings.Bitrate : "8M",
                Fps = LinuxVisionSettings.LegacyFrameRates.Contains(settings.Fps) ? settings.Fps : 60,
                Acceleration = wasSoftware ? "Software" : settings.Acceleration
            };
        }
        // Migración: Forzada era un cuarto modo y HardwareBackend podía ser manual.
        // Ahora el perfil y el proveedor resuelven el backend automáticamente.
        if (settings.Acceleration == "Forced")
            settings = settings with { Acceleration = "Automatic", HardwareBackend = LinuxVisionAcceleration.DefaultBackend };
        if (settings.Acceleration == "Custom" && settings.CustomAcceleration is null)
            settings = settings with { Acceleration = "Automatic" };
        // El backend del perfil personalizado es una decisión explícita del usuario.
        if (settings.Acceleration != "Custom")
            settings = settings with { HardwareBackend = LinuxVisionAcceleration.DefaultBackend };
        settings.Validate();
        return settings;
    }
    public void Save(LinuxVisionSettings settings)
    {
        settings.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, _path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
