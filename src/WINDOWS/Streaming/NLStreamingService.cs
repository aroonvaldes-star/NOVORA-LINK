using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NOVORA.Streaming;

public enum NLStreamMode
{
    Rtmp,
    ObsWebSocket
}

public enum NLStreamVideoSource
{
    Desktop,
    VisionEngine,
    Window,
    Camera,
    Custom
}

public sealed record NLStreamVideoSourceOption(
    NLStreamVideoSource Kind,
    string Input,
    string Label,
    string Detail = "")
{
    public override string ToString() => Label;
}

public sealed record NLStreamAudioSourceOption(
    string DeviceId,
    string Label,
    string Detail = "",
    bool IsMonitor = false,
    bool IsRunning = false,
    bool IsDefaultSinkMonitor = false)
{
    public override string ToString() => Label;
}

/// <summary>
/// Proveedor de frames RGBA en vivo (por ejemplo VisionEngine) para alimentar ffmpeg sin capturar el escritorio.
/// </summary>
public delegate bool NLStreamFrameProvider(
    ref long lastSequence,
    ref byte[]? rgbaBuffer,
    out int width,
    out int height,
    out bool updated);

/// <summary>
/// Callback de bloques PCM16LE estéreo a 48 kHz recibidos desde una sesión de audio en vivo.
/// </summary>
public delegate void NLStreamAudioChunkHandler(ReadOnlySpan<byte> pcm16Le);

/// <summary>
/// Sesión de captura de audio en vivo que entrega PCM16LE estéreo a 48 kHz al flujo de transmisión/grabación.
/// </summary>
public interface INLStreamAudioSession : IDisposable
{
    void Start(NLStreamAudioChunkHandler onPcm16Le);
}

/// <summary>
/// Fábrica opcional de sesiones de audio PCM en vivo (p. ej. Windows WASAPI Loopback/Capture o audio interno de VisionEngine).
/// Devuelve null si el dispositivo debe abrirse directamente mediante ffmpeg (p. ej. PulseAudio, dshow o AVFoundation).
/// </summary>
public delegate INLStreamAudioSession? NLStreamAudioSessionFactory(
    NLStreamSettings settings,
    string deviceId,
    bool isMicrophone);

public enum NLStreamMonitorState
{
    Idle,
    Active,
    Reconnecting,
    Error,
    NoSignal
}

/// <summary>
/// Muestra mínima del monitor. Un valor null significa "la fuente no lo reporta",
/// nunca cero. La UI debe marshalear el evento a su dispatcher.
/// </summary>
public sealed record NLStreamMonitorSample(
    DateTimeOffset UpdatedAtUtc,
    NLStreamMode Mode,
    NLStreamMonitorState State,
    double? Fps,
    double? BitrateKbps,
    TimeSpan? Duration,
    double? SpeedX,
    double? Congestion,
    long? SkippedFrames,
    string Detail)
{
    public string ModeLabel => Mode == NLStreamMode.ObsWebSocket ? "OBS WebSocket" : "RTMP / ffmpeg";
    public string StateLabel => State switch
    {
        NLStreamMonitorState.Active => "Activo",
        NLStreamMonitorState.Reconnecting => "Reconectando",
        NLStreamMonitorState.Error => "Error reportado por la fuente",
        NLStreamMonitorState.NoSignal => "Sin señal del codificador",
        _ => "Detenido"
    };
    public bool IsActive => State is NLStreamMonitorState.Active or NLStreamMonitorState.Reconnecting;

    public string FpsLabel => Fps is { } fps
        ? fps.ToString("0.0", CultureInfo.InvariantCulture)
        : "—";
    public string BitrateLabel => BitrateKbps is { } kbps && kbps > 0
        ? kbps >= 1000
            ? (kbps / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " Mbps"
            : kbps.ToString("0", CultureInfo.InvariantCulture) + " kbps"
        : "—";
    public string DurationLabel => Duration is { } duration
        ? duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
        : "—";
    public string HealthCaption => Mode == NLStreamMode.Rtmp ? "VELOCIDAD ffmpeg" : "CONGESTIÓN OBS";
    public string HealthLabel => Mode == NLStreamMode.Rtmp
        ? SpeedX is { } speed ? speed.ToString("0.00", CultureInfo.InvariantCulture) + "x" : "—"
        : Congestion is { } congestion ? congestion.ToString("0.##", CultureInfo.InvariantCulture) : "—";
}

/// <summary>
/// Ajustes de transmisión. Los valores avanzados son opcionales: con los valores
/// por defecto el comportamiento sigue siendo el mismo que en la versión anterior.
/// Las credenciales nunca se incluyen en los eventos de estado o monitor.
/// </summary>
public sealed record NLStreamSettings
{
    public NLStreamMode Mode { get; set; } = NLStreamMode.Rtmp;
    public NLStreamVideoSource VideoSource { get; set; } = NLStreamVideoSource.Desktop;
    /// <summary>
    /// Identificador opcional según VideoSource:
    /// Desktop = vacío / "desktop" (predeterminado), geometría Windows ("desktop:X,Y,W,H" o "monitor:X,Y,W,H"), display X11 (":0.0" o ":0.0+X,Y|WxH") o índice AVFoundation;
    /// Window = título en Windows o window_id (0x...) en Linux;
    /// Camera = nombre dshow en Windows, ruta /dev/videoN en Linux o índice AVFoundation en macOS;
    /// Custom = URL/ruta de entrada ffmpeg;
    /// VisionEngine = etiqueta/resolución informativa (usa el proveedor de frames en vivo).
    /// </summary>
    public string VideoSourceInput { get; set; } = "";
    public string VideoSourceLabel { get; set; } = "";
    /// <summary>Activa composición de doble pantalla (2 fuentes combinadas: lado a lado, arriba/abajo o PiP).</summary>
    public bool DualScreenEnabled { get; set; }
    public NLStreamVideoSource SecondaryVideoSource { get; set; } = NLStreamVideoSource.Desktop;
    public string SecondaryVideoSourceInput { get; set; } = "";
    public string SecondaryVideoSourceLabel { get; set; } = "";
    /// <summary>side-by-side, pip-br, pip-bl o top-bottom.</summary>
    public string DualScreenLayout { get; set; } = "side-by-side";
    public int DualScreenPipScalePercent { get; set; } = 28;
    public string RtmpUrl { get; set; } = "rtmp://";
    public string RtmpKey { get; set; } = "";
    public int BitrateKbps { get; set; } = 4500;
    public int Fps { get; set; } = 30;

    public string ObsHost { get; set; } = "127.0.0.1";
    public int ObsPort { get; set; } = 4455;
    public string ObsPassword { get; set; } = "";
    /// <summary>Escena de OBS a activar antes de StartStream. Vacío = no cambiar escena.</summary>
    public string ObsScene { get; set; } = "";

    /// <summary>auto, libx264, h264_nvenc, h264_qsv o h264_amf.</summary>
    public string Encoder { get; set; } = "auto";
    public string Preset { get; set; } = "veryfast";
    public string Tune { get; set; } = "zerolatency";
    public int KeyframeSeconds { get; set; } = 2;
    public bool AudioEnabled { get; set; }
    public int AudioBitrateKbps { get; set; } = 160;
    /// <summary>Audio del sistema / salida (monitor PulseAudio en Linux, dshow en Windows). Vacío = default en Linux.</summary>
    public string AudioDevice { get; set; } = "";
    /// <summary>Habilita captura adicional de micrófono (entrada de audio) junto o aparte del audio del sistema.</summary>
    public bool MicrophoneEnabled { get; set; }
    /// <summary>Dispositivo de micrófono (entrada PulseAudio en Linux, dshow en Windows, índice AVFoundation en macOS).</summary>
    public string MicrophoneDevice { get; set; } = "";
    public string VideoFilter { get; set; } = "";
    public string PixelFormat { get; set; } = "yuv420p";
    public bool LowLatency { get; set; } = true;
    /// <summary>Carpeta personalizada para grabaciones REC (MKV). Vacío = carpeta predeterminada del sistema.</summary>
    public string RecordingDirectory { get; set; } = "";

    public static IReadOnlyList<string> Encoders => ["auto", "libx264", "h264_nvenc", "h264_qsv", "h264_amf"];
    public static IReadOnlyList<string> Presets =>
        ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];

    public static string DescribeVideoSource(NLStreamVideoSource source, string? input = null, string? label = null)
    {
        if (!string.IsNullOrWhiteSpace(label)) return label.Trim();
        string clean = input?.Trim() ?? "";
        if (string.Equals(clean, NLStreamingService.WaylandPortalMonitorInput, StringComparison.OrdinalIgnoreCase))
            return "Monitor / Pantalla (Portal Wayland)";
        if (string.Equals(clean, NLStreamingService.WaylandPortalWindowInput, StringComparison.OrdinalIgnoreCase))
            return "Ventana de aplicación (Portal Wayland)";
        return source switch
        {
            NLStreamVideoSource.VisionEngine => "VisionEngine (Teléfono)",
            NLStreamVideoSource.Window => string.IsNullOrEmpty(clean) ? "Ventana específica" : $"Ventana ({clean})",
            NLStreamVideoSource.Camera => string.IsNullOrEmpty(clean) ? "Cámara / Capturadora" : $"Cámara ({clean})",
            NLStreamVideoSource.Custom => string.IsNullOrEmpty(clean) ? "Fuente personalizada" : $"Personalizada ({clean})",
            _ => string.IsNullOrEmpty(clean) ? "Pantalla completa" : $"Pantalla ({clean})"
        };
    }
}

public sealed record NLStreamProfile
{
    public string Name { get; set; } = "";
    public NLStreamSettings Settings { get; set; } = new();
}

public sealed record NLStreamSettingsCatalog(
    NLStreamSettings Active,
    string ActiveProfileName,
    IReadOnlyList<NLStreamProfile> Profiles,
    bool AudioConfigured = false);

/// <summary>
/// Persistencia atómica de ajustes y perfiles LIVE / REC (compartida por Windows, Linux y macOS).
/// Las claves (RtmpKey y ObsPassword) se guardan cifradas localmente (AES-256-CBC + HMAC-SHA256)
/// y nunca en texto plano en disco.
/// </summary>
public sealed class NLStreamSettingsStore
{
    private const string EncryptedSecretPrefix = "enc:v1:";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;

    public string FilePath => _path;

    public NLStreamSettingsStore(string? path = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? GetDefaultPath() : path;
    }

    public static string GetDefaultPath()
    {
        string dir;
        if (OperatingSystem.IsWindows())
        {
            dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVORA-LINK");
        }
        else if (OperatingSystem.IsMacOS())
        {
            dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support", "NOVORA-LINK");
        }
        else
        {
            string xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } configured
                ? configured
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            dir = Path.Combine(xdg, "novora-link-linux");
        }
        return Path.Combine(dir, "streaming.json");
    }

    public bool Exists => File.Exists(_path);

    public NLStreamSettings Load() => LoadCatalog().Active;

    public NLStreamSettingsCatalog LoadCatalog()
    {
        if (!File.Exists(_path))
            return new NLStreamSettingsCatalog(new NLStreamSettings(), "", Array.Empty<NLStreamProfile>());

        PersistedStreamSettings? dto = JsonSerializer.Deserialize<PersistedStreamSettings>(
            File.ReadAllText(_path), JsonOptions);
        if (dto is null)
            return new NLStreamSettingsCatalog(new NLStreamSettings(), "", Array.Empty<NLStreamProfile>());

        NLStreamSettings active = ToSettings(dto);
        var profiles = new List<NLStreamProfile>();
        if (dto.Profiles is { Count: > 0 })
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PersistedStreamProfile entry in dto.Profiles)
            {
                string name = entry?.Name?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(name) || entry?.Settings is null || !seen.Add(name))
                    continue;
                profiles.Add(new NLStreamProfile
                {
                    Name = name,
                    Settings = ToSettings(entry.Settings)
                });
            }
        }

        string activeName = dto.ActiveProfileName?.Trim() ?? "";
        if (!string.IsNullOrEmpty(activeName) &&
            !profiles.Any(p => string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase)))
        {
            activeName = "";
        }

        return new NLStreamSettingsCatalog(active, activeName, profiles, dto.AudioConfigured);
    }

    public void Save(NLStreamSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        PersistedStreamSettings? existing = TryReadExistingRaw();
        PersistedStreamSettings dto = ToPersisted(NLStreamingService.ValidateForPersistence(settings));
        dto.ActiveProfileName = existing?.ActiveProfileName ?? "";
        dto.Profiles = existing?.Profiles ?? new List<PersistedStreamProfile>();
        dto.AudioConfigured = true;
        WriteAtomic(dto);
    }

    public NLStreamSettingsCatalog SaveProfile(string profileName, NLStreamSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string cleanName = (profileName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(cleanName))
            throw new ArgumentException("El nombre del perfil de stream no puede estar vacío.", nameof(profileName));
        if (cleanName.Length > 80)
            cleanName = cleanName[..80].Trim();

        NLStreamSettings clean = NLStreamingService.ValidateForPersistence(settings);
        PersistedStreamSettings? existing = TryReadExistingRaw();
        List<PersistedStreamProfile> profiles = existing?.Profiles is { Count: > 0 }
            ? existing.Profiles.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Name) && p.Settings is not null).ToList()
            : new List<PersistedStreamProfile>();

        PersistedStreamSettings profileDto = ToPersisted(clean);
        int idx = profiles.FindIndex(p => string.Equals(p.Name.Trim(), cleanName, StringComparison.OrdinalIgnoreCase));
        var entry = new PersistedStreamProfile { Name = cleanName, Settings = profileDto };
        if (idx >= 0) profiles[idx] = entry;
        else profiles.Add(entry);

        PersistedStreamSettings root = ToPersisted(clean);
        root.ActiveProfileName = cleanName;
        root.Profiles = profiles;
        root.AudioConfigured = true;
        WriteAtomic(root);
        return LoadCatalog();
    }

    public NLStreamSettingsCatalog DeleteProfile(string profileName)
    {
        string cleanName = (profileName ?? "").Trim();
        PersistedStreamSettings existing = TryReadExistingRaw() ?? new PersistedStreamSettings();
        List<PersistedStreamProfile> profiles = existing.Profiles ?? new List<PersistedStreamProfile>();
        profiles.RemoveAll(p => p is null || string.Equals(p.Name?.Trim(), cleanName, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(existing.ActiveProfileName?.Trim(), cleanName, StringComparison.OrdinalIgnoreCase))
            existing.ActiveProfileName = "";
        existing.Profiles = profiles;
        WriteAtomic(existing);
        return LoadCatalog();
    }

    private PersistedStreamSettings? TryReadExistingRaw()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            return JsonSerializer.Deserialize<PersistedStreamSettings>(File.ReadAllText(_path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private void WriteAtomic(PersistedStreamSettings dto)
    {
        string fullPath = Path.GetFullPath(_path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        string temp = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(dto, JsonOptions), Encoding.UTF8);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { }
            }
        }
    }

    private static NLStreamSettings ToSettings(PersistedStreamSettings dto) => new()
    {
        Mode = Enum.IsDefined(typeof(NLStreamMode), dto.Mode) ? dto.Mode : NLStreamMode.Rtmp,
        VideoSource = Enum.IsDefined(typeof(NLStreamVideoSource), dto.VideoSource)
            ? dto.VideoSource
            : NLStreamVideoSource.Desktop,
        VideoSourceInput = dto.VideoSourceInput?.Trim() ?? "",
        VideoSourceLabel = dto.VideoSourceLabel?.Trim() ?? "",
        DualScreenEnabled = dto.DualScreenEnabled,
        SecondaryVideoSource = Enum.IsDefined(typeof(NLStreamVideoSource), dto.SecondaryVideoSource)
            ? dto.SecondaryVideoSource
            : NLStreamVideoSource.Desktop,
        SecondaryVideoSourceInput = dto.SecondaryVideoSourceInput?.Trim() ?? "",
        SecondaryVideoSourceLabel = dto.SecondaryVideoSourceLabel?.Trim() ?? "",
        DualScreenLayout = string.IsNullOrWhiteSpace(dto.DualScreenLayout) ? "side-by-side" : dto.DualScreenLayout.Trim(),
        DualScreenPipScalePercent = dto.DualScreenPipScalePercent is >= 15 and <= 50 ? dto.DualScreenPipScalePercent : 28,
        RtmpUrl = dto.RtmpUrl?.Trim() ?? "",
        RtmpKey = UnprotectSecret(dto.RtmpKeyProtected),
        BitrateKbps = dto.BitrateKbps is >= 100 and <= 100_000 ? dto.BitrateKbps : 4500,
        Fps = dto.Fps is >= 1 and <= 120 ? dto.Fps : 30,
        ObsHost = string.IsNullOrWhiteSpace(dto.ObsHost) ? "127.0.0.1" : dto.ObsHost.Trim(),
        ObsPort = dto.ObsPort is >= 1 and <= 65535 ? dto.ObsPort : 4455,
        ObsPassword = UnprotectSecret(dto.ObsPasswordProtected),
        ObsScene = dto.ObsScene?.Trim() ?? "",
        Encoder = string.IsNullOrWhiteSpace(dto.Encoder) ? "auto" : dto.Encoder.Trim(),
        Preset = string.IsNullOrWhiteSpace(dto.Preset) ? "veryfast" : dto.Preset.Trim(),
        Tune = string.IsNullOrWhiteSpace(dto.Tune) ? "zerolatency" : dto.Tune.Trim(),
        KeyframeSeconds = dto.KeyframeSeconds is >= 1 and <= 10 ? dto.KeyframeSeconds : 2,
        AudioEnabled = dto.AudioEnabled,
        AudioBitrateKbps = dto.AudioBitrateKbps is >= 32 and <= 320 ? dto.AudioBitrateKbps : 160,
        AudioDevice = dto.AudioDevice?.Trim() ?? "",
        MicrophoneEnabled = dto.MicrophoneEnabled,
        MicrophoneDevice = dto.MicrophoneDevice?.Trim() ?? "",
        VideoFilter = dto.VideoFilter?.Trim() ?? "",
        PixelFormat = string.IsNullOrWhiteSpace(dto.PixelFormat) ? "yuv420p" : dto.PixelFormat.Trim(),
        LowLatency = dto.LowLatency,
        RecordingDirectory = NLStreamingService.SanitizeLoadedRecordingDirectory(dto.RecordingDirectory)
    };

    private static PersistedStreamSettings ToPersisted(NLStreamSettings clean) => new()
    {
        Mode = clean.Mode,
        VideoSource = clean.VideoSource,
        VideoSourceInput = clean.VideoSourceInput,
        VideoSourceLabel = clean.VideoSourceLabel,
        DualScreenEnabled = clean.DualScreenEnabled,
        SecondaryVideoSource = clean.SecondaryVideoSource,
        SecondaryVideoSourceInput = clean.SecondaryVideoSourceInput,
        SecondaryVideoSourceLabel = clean.SecondaryVideoSourceLabel,
        DualScreenLayout = clean.DualScreenLayout,
        DualScreenPipScalePercent = clean.DualScreenPipScalePercent,
        RtmpUrl = clean.RtmpUrl,
        RtmpKeyProtected = ProtectSecret(clean.RtmpKey),
        BitrateKbps = clean.BitrateKbps,
        Fps = clean.Fps,
        ObsHost = clean.ObsHost,
        ObsPort = clean.ObsPort,
        ObsPasswordProtected = ProtectSecret(clean.ObsPassword),
        ObsScene = clean.ObsScene,
        Encoder = clean.Encoder,
        Preset = clean.Preset,
        Tune = clean.Tune,
        KeyframeSeconds = clean.KeyframeSeconds,
        AudioEnabled = clean.AudioEnabled,
        AudioBitrateKbps = clean.AudioBitrateKbps,
        AudioDevice = clean.AudioDevice,
        MicrophoneEnabled = clean.MicrophoneEnabled,
        MicrophoneDevice = clean.MicrophoneDevice,
        VideoFilter = clean.VideoFilter,
        PixelFormat = clean.PixelFormat,
        LowLatency = clean.LowLatency,
        RecordingDirectory = clean.RecordingDirectory
    };

    private static (byte[] EncKey, byte[] MacKey) DeriveLocalKeys()
    {
        string seed = $"NOVORA-LINK-STREAM-V1|{Environment.UserName}|{Environment.MachineName}|{Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)}";
        byte[] encKey = SHA256.HashData(Encoding.UTF8.GetBytes("enc:" + seed));
        byte[] macKey = SHA256.HashData(Encoding.UTF8.GetBytes("mac:" + seed));
        return (encKey, macKey);
    }

    private static string ProtectSecret(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        (byte[] encKey, byte[] macKey) = DeriveLocalKeys();
        byte[] iv = RandomNumberGenerator.GetBytes(16);
        byte[] plainBytes = Encoding.UTF8.GetBytes(plain);
        byte[] cipher;
        using (var aes = Aes.Create())
        {
            aes.KeySize = 256;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = encKey;
            aes.IV = iv;
            using ICryptoTransform encryptor = aes.CreateEncryptor();
            cipher = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
        }

        byte[] ivAndCipher = new byte[iv.Length + cipher.Length];
        Buffer.BlockCopy(iv, 0, ivAndCipher, 0, iv.Length);
        Buffer.BlockCopy(cipher, 0, ivAndCipher, iv.Length, cipher.Length);
        byte[] mac = HMACSHA256.HashData(macKey, ivAndCipher);

        byte[] payload = new byte[mac.Length + ivAndCipher.Length];
        Buffer.BlockCopy(mac, 0, payload, 0, mac.Length);
        Buffer.BlockCopy(ivAndCipher, 0, payload, mac.Length, ivAndCipher.Length);
        return EncryptedSecretPrefix + Convert.ToBase64String(payload);
    }

    private static string UnprotectSecret(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return "";
        string value = stored.Trim();
        if (!value.StartsWith(EncryptedSecretPrefix, StringComparison.Ordinal))
            return "";
        try
        {
            byte[] payload = Convert.FromBase64String(value[EncryptedSecretPrefix.Length..]);
            if (payload.Length < 32 + 16 + 16) return "";

            (byte[] encKey, byte[] macKey) = DeriveLocalKeys();
            ReadOnlySpan<byte> expectedMac = payload.AsSpan(0, 32);
            byte[] ivAndCipher = payload[32..];
            byte[] actualMac = HMACSHA256.HashData(macKey, ivAndCipher);
            if (!CryptographicOperations.FixedTimeEquals(expectedMac, actualMac))
                return "";

            byte[] iv = ivAndCipher[..16];
            byte[] cipher = ivAndCipher[16..];
            using var aes = Aes.Create();
            aes.KeySize = 256;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = encKey;
            aes.IV = iv;
            using ICryptoTransform decryptor = aes.CreateDecryptor();
            byte[] plain = decryptor.TransformFinalBlock(cipher, 0, cipher.Length);
            return Encoding.UTF8.GetString(plain);
        }
        catch
        {
            return "";
        }
    }

    private sealed class PersistedStreamProfile
    {
        public string Name { get; set; } = "";
        public PersistedStreamSettings? Settings { get; set; }
    }

    private sealed class PersistedStreamSettings
    {
        public NLStreamMode Mode { get; set; } = NLStreamMode.Rtmp;
        public NLStreamVideoSource VideoSource { get; set; } = NLStreamVideoSource.Desktop;
        public string VideoSourceInput { get; set; } = "";
        public string VideoSourceLabel { get; set; } = "";
        public bool DualScreenEnabled { get; set; }
        public NLStreamVideoSource SecondaryVideoSource { get; set; } = NLStreamVideoSource.Desktop;
        public string SecondaryVideoSourceInput { get; set; } = "";
        public string SecondaryVideoSourceLabel { get; set; } = "";
        public string DualScreenLayout { get; set; } = "side-by-side";
        public int DualScreenPipScalePercent { get; set; } = 28;
        public string RtmpUrl { get; set; } = "";
        public string RtmpKeyProtected { get; set; } = "";
        public int BitrateKbps { get; set; } = 4500;
        public int Fps { get; set; } = 30;
        public string ObsHost { get; set; } = "127.0.0.1";
        public int ObsPort { get; set; } = 4455;
        public string ObsPasswordProtected { get; set; } = "";
        public string ObsScene { get; set; } = "";
        public string Encoder { get; set; } = "auto";
        public string Preset { get; set; } = "veryfast";
        public string Tune { get; set; } = "zerolatency";
        public int KeyframeSeconds { get; set; } = 2;
        public bool AudioEnabled { get; set; }
        public int AudioBitrateKbps { get; set; } = 160;
        public string AudioDevice { get; set; } = "";
        public bool MicrophoneEnabled { get; set; }
        public string MicrophoneDevice { get; set; } = "";
        public string VideoFilter { get; set; } = "";
        public string PixelFormat { get; set; } = "yuv420p";
        public bool LowLatency { get; set; } = true;
        public string RecordingDirectory { get; set; } = "";
        public string ActiveProfileName { get; set; } = "";
        public bool AudioConfigured { get; set; }
        public List<PersistedStreamProfile>? Profiles { get; set; }
    }
}

/// <summary>
/// Backend compartido por Windows (WPF) y Linux (Avalonia). RTMP usa ffmpeg;
/// OBS usa WebSocket v5. El monitor se alimenta de stderr de ffmpeg o de
/// GetStreamStatus de OBS, según el modo.
/// </summary>
public sealed class NLStreamingService : IAsyncDisposable
{
    public const string WaylandPortalMonitorInput = "wayland-portal:monitor";
    public const string WaylandPortalWindowInput = "wayland-portal:window";
    public const string VisionEngineAudioDevice = "vision-audio";
    public const string WindowsLoopbackDefaultDevice = "wasapi-loopback:default";
    public const string WindowsLoopbackPrefix = "wasapi-loopback:";
    public const string WindowsMicDefaultDevice = "wasapi-capture:default";
    public const string WindowsMicPrefix = "wasapi-capture:";

    private static readonly Regex FfmpegProgress = new(
        @"frame=\s*(?<frame>\d+)\s+fps=\s*(?<fps>[\d.]+).*?(?:q=\s*(?<q>[\d.]+))?.*?(?:time=\s*(?<time>\d+:\d+:\d+(?:\.\d+)?))?.*?bitrate=\s*(?<bitrate>[\d.]+)\s*kbits/s.*?speed=\s*(?<speed>[\d.]+)x",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Sin señal del codificador durante este tiempo se marca NoSignal, no 0.</summary>
    private static readonly TimeSpan SignalTimeout = TimeSpan.FromSeconds(4);
    private static readonly Regex FfmpegFailure = new(
        @"(?i)\b(error|failed|failure|refused|unauthorized|forbidden|not found|broken pipe|connection reset|could not|invalid|end of file|cannot read rtmp|server error|badname|rejected|not divisible by 2|no such|permission denied|unknown encoder|i/o error|input/output error|conversion failed|operation not permitted|timed out)\b|\b(40[34]|50[023])\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly SemaphoreSlim _obsGate = new(1, 1);
    private Process? _ffmpeg;
    private RtmpLoopbackProxy? _rtmpProxy;
    private RawVideoLoopbackFeed? _liveRawVideoFeed;
    private List<RawAudioLoopbackFeed>? _liveRawAudioFeeds;
    private Process? _recFfmpeg;
    private RawVideoLoopbackFeed? _recRawVideoFeed;
    private List<RawAudioLoopbackFeed>? _recRawAudioFeeds;
    private ClientWebSocket? _obs;
    private CancellationTokenSource? _monitorCts;
    private Task? _monitorTask;
    private NLStreamMonitorSample? _lastSample;
    private NLStreamFrameProvider? _visionFrameProvider;
    private NLStreamAudioSessionFactory? _audioSessionFactory;
    private volatile bool _isLive;
    private volatile bool _isRecording;
    private bool _stoppingFfmpeg;
    private bool _stoppingRecFfmpeg;
    private volatile string? _lastFfmpegError;
    private volatile string? _lastProxyError;
    private volatile string? _lastRecFfmpegError;
    private NLStreamMode _monitorMode = NLStreamMode.Rtmp;
    private DateTimeOffset? _lastSignalUtc;
    private long? _obsLastBytes;
    private DateTimeOffset? _obsLastBytesAt;
    private double? _obsBitrateKbps;

    public event Action<string>? StatusChanged;
    public event Action<NLStreamMonitorSample>? MonitorChanged;
    public event Action<bool, string?>? RecordingChanged;

    public bool IsLive => _isLive;
    public bool IsRecording => _isRecording;
    public string? LastRecordingPath { get; private set; }
    public NLStreamMonitorSample? LastSample => _lastSample;

    public void SetVisionEngineFrameProvider(NLStreamFrameProvider? provider) =>
        _visionFrameProvider = provider;

    public void SetAudioSessionFactory(NLStreamAudioSessionFactory? factory) =>
        _audioSessionFactory = factory;

    public async Task StartAsync(NLStreamSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_isLive) throw new InvalidOperationException("La transmisión ya está activa.");

        NLStreamSettings normalized = Normalize(settings);
        _monitorMode = normalized.Mode;
        if (normalized.Mode == NLStreamMode.Rtmp)
        {
            StartFfmpeg(normalized);
            if (!_isLive) return;
        }
        else
        {
            await ObsConnectAsync(normalized, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(normalized.ObsScene))
            {
                var scene = new JsonObject { ["sceneName"] = normalized.ObsScene.Trim() };
                JsonObject response = await ObsRequestAsync("SetCurrentScene", ct, scene).ConfigureAwait(false);
                EnsureOk(response, "OBS no pudo activar la escena solicitada");
            }
            JsonObject started = await ObsRequestAsync("StartStream", ct).ConfigureAwait(false);
            EnsureOk(started, "OBS no pudo iniciar la transmisión");
            _isLive = true;
            Report("OBS: transmisión iniciada.");
        }

        _lastSignalUtc = null;
        _obsLastBytes = null;
        _obsLastBytesAt = null;
        _obsBitrateKbps = null;
        if (!_isLive) return;
        StartMonitor(normalized.Mode);
        if (!_isLive) return;
        Publish(IdleSample(normalized.Mode,
            "Esperando la primera respuesta real del codificador u OBS."));
    }

    public async Task StopAsync(NLStreamSettings settings, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await StopMonitorAsync().ConfigureAwait(false);

        if (settings.Mode == NLStreamMode.Rtmp)
        {
            await StopFfmpegAsync().ConfigureAwait(false);
        }
        else
        {
            if (_obs is null || _obs.State != WebSocketState.Open)
                await ObsConnectAsync(Normalize(settings), ct).ConfigureAwait(false);
            JsonObject response = await ObsRequestAsync("StopStream", ct).ConfigureAwait(false);
            EnsureOk(response, "OBS no pudo detener la transmisión");
            Report("OBS: transmisión detenida.");
        }

        _isLive = false;
        _lastSignalUtc = null;
        _obsLastBytes = null;
        _obsLastBytesAt = null;
        _obsBitrateKbps = null;
        Publish(IdleSample(settings.Mode, "Transmisión detenida."));
    }

    /// <summary>Fuerza una lectura inmediata del monitor sin reiniciar la transmisión.</summary>
    public async Task RefreshMonitorAsync(CancellationToken ct = default)
    {
        if (_monitorMode == NLStreamMode.ObsWebSocket && _isLive && _obs is { State: WebSocketState.Open })
        {
            NLStreamMonitorSample? sample = await ReadObsStatusAsync(ct).ConfigureAwait(false);
            if (sample is not null)
            {
                Publish(sample);
                return;
            }
        }

        if (_monitorMode == NLStreamMode.Rtmp && _isLive)
        {
            // Nunca republica una métrica antigua como si fuera fresca.
            if (IsFfmpegSignalStale)
            {
                Publish(NoSignalSample("ffmpeg sigue abierto, pero no reporta progreso."));
            }
            else if (_lastSample is not null)
            {
                Publish(_lastSample with { UpdatedAtUtc = DateTimeOffset.UtcNow });
            }
            return;
        }

        Publish(IdleSample(_monitorMode, "Transmisión detenida."));
    }

    private bool IsFfmpegSignalStale =>
        _lastSignalUtc is null || DateTimeOffset.UtcNow - _lastSignalUtc.Value > SignalTimeout;

    public static bool IsWaylandPortalInput(string? input) =>
        string.Equals(input?.Trim(), WaylandPortalMonitorInput, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(input?.Trim(), WaylandPortalWindowInput, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Detecta sesión Wayland comprobando WAYLAND_DISPLAY y XDG_SESSION_TYPE antes que DISPLAY,
    /// ya que XWayland exporta DISPLAY mientras x11grab captura en negro sobre Wayland.
    /// </summary>
    internal static bool IsWaylandSession(string? waylandDisplay = null, string? xdgSessionType = null)
    {
        string? wl = waylandDisplay ?? Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
        if (!string.IsNullOrWhiteSpace(wl))
            return true;

        string? sessionType = xdgSessionType ?? Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        return string.Equals(sessionType?.Trim(), "wayland", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExplicitX11Input(NLStreamVideoSource source, string? input)
    {
        string clean = input?.Trim() ?? "";
        if (clean.Length == 0) return false;
        return source switch
        {
            NLStreamVideoSource.Desktop => clean.StartsWith(':'),
            NLStreamVideoSource.Window => clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    internal static bool UsesFrameProvider(NLStreamSettings s) =>
        UsesFrameProvider(s, isLinuxOverride: null, isWaylandOverride: null);

    internal static bool UsesFrameProvider(
        NLStreamSettings s,
        bool? isLinuxOverride,
        bool? isWaylandOverride)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.DualScreenEnabled)
            return true;
        if (s.VideoSource == NLStreamVideoSource.VisionEngine)
            return true;

        if (s.VideoSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window)
        {
            if (IsWaylandPortalInput(s.VideoSourceInput))
                return true;

            bool isLinux = isLinuxOverride ?? OperatingSystem.IsLinux();
            if (isLinux && !IsExplicitX11Input(s.VideoSource, s.VideoSourceInput))
            {
                bool isWayland = isWaylandOverride ?? IsWaylandSession();
                if (isWayland)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Descubre fuentes de video disponibles de forma asíncrona en un hilo de fondo
    /// para evitar bloquear el hilo de interfaz durante el sondeo de ffmpeg/dispositivos.
    /// Nunca lanza excepciones.
    /// </summary>
    public static Task<IReadOnlyList<NLStreamVideoSourceOption>> DiscoverVideoSourcesAsync(
        bool visionEngineActive = false,
        string? visionEngineDetail = null,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => DiscoverVideoSources(visionEngineActive, visionEngineDetail), cancellationToken);

    /// <summary>
    /// Descubre fuentes de video disponibles en el sistema operativo actual (VisionEngine,
    /// pantallas/monitores, cámaras/capturadoras y ventanas abiertas). Nunca lanza excepciones.
    /// </summary>
    public static IReadOnlyList<NLStreamVideoSourceOption> DiscoverVideoSources(
        bool visionEngineActive = false,
        string? visionEngineDetail = null)
    {
        bool linuxWayland = OperatingSystem.IsLinux() && IsWaylandSession();
        var list = new List<NLStreamVideoSourceOption>
        {
            new(
                NLStreamVideoSource.VisionEngine,
                "",
                "VisionEngine (Teléfono Android)",
                visionEngineActive
                    ? (string.IsNullOrWhiteSpace(visionEngineDetail) ? "Señal activa" : visionEngineDetail)
                    : "Inicia VER PANTALLA para activar")
        };

        if (linuxWayland)
        {
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Desktop,
                WaylandPortalMonitorInput,
                "Monitor / Pantalla (Portal Wayland)",
                "xdg-desktop-portal · PipeWire"));
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Window,
                WaylandPortalWindowInput,
                "Ventana de aplicación (Portal Wayland)",
                "xdg-desktop-portal · PipeWire"));
        }
        else
        {
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Desktop,
                OperatingSystem.IsWindows() ? "desktop" : "",
                "Pantalla completa (predeterminada)",
                OperatingSystem.IsWindows() ? "gdigrab · desktop" :
                OperatingSystem.IsMacOS() ? "avfoundation · pantalla principal" :
                "x11grab · escritorio actual"));
        }

        try
        {
            if (OperatingSystem.IsLinux())
            {
                if (!linuxWayland)
                    DiscoverLinuxMonitors(list);
                DiscoverLinuxCameras(list);
                if (!linuxWayland)
                    DiscoverLinuxWindows(list);
            }
            else if (OperatingSystem.IsWindows())
            {
                DiscoverWindowsMonitors(list);
                DiscoverWindowsCameras(list);
                DiscoverWindowsWindows(list);
            }
            else if (OperatingSystem.IsMacOS())
            {
                DiscoverMacAvFoundationDevices(list);
            }
        }
        catch
        {
            // La enumeración de dispositivos es de mejor esfuerzo; el usuario siempre puede escribir la fuente manualmente.
        }

        return list;
    }

    private static readonly Regex XrandrActiveMonitorRegex = new(
        @"^\s*\d+:\s+\S+\s+(?<w>\d+)(?:/\d+)?x(?<h>\d+)(?:/\d+)?(?<x>[+-]\d+)(?<y>[+-]\d+)\s+(?<name>\S+)",
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex LinuxWindowIdSuffixRegex = new(
        @"\s*\(0x[0-9a-fA-F]+\)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Parsea la salida de <c>xrandr --listactivemonitors</c> soportando coordenadas positivas y negativas.
    /// </summary>
    public static IReadOnlyList<NLStreamVideoSourceOption> ParseXrandrActiveMonitors(
        string? output,
        string baseDisplay = ":0.0")
    {
        var results = new List<NLStreamVideoSourceOption>();
        if (string.IsNullOrWhiteSpace(output)) return results;

        string cleanDisplay = string.IsNullOrWhiteSpace(baseDisplay) ? ":0.0" : baseDisplay.Trim();
        if (!cleanDisplay.Contains('.')) cleanDisplay += ".0";

        foreach (Match m in XrandrActiveMonitorRegex.Matches(output))
        {
            if (!int.TryParse(m.Groups["w"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int w) ||
                !int.TryParse(m.Groups["h"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int h) ||
                !int.TryParse(m.Groups["x"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(m.Groups["y"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int y))
                continue;

            if (w is < 2 or > 16384 || h is < 2 or > 16384)
                continue;

            string name = m.Groups["name"].Value.Trim();
            if (name.Length == 0) continue;

            string xNorm = x.ToString(CultureInfo.InvariantCulture);
            string yNorm = y.ToString(CultureInfo.InvariantCulture);
            string spec = $"{cleanDisplay}+{xNorm},{yNorm}|{w.ToString(CultureInfo.InvariantCulture)}x{h.ToString(CultureInfo.InvariantCulture)}";
            results.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Desktop,
                spec,
                $"Monitor {name} ({w}×{h})",
                $"x11grab · {cleanDisplay}+{xNorm},{yNorm}"));
        }

        return results;
    }

    /// <summary>
    /// Resuelve un <c>window_id</c> X11 guardado contra la lista actual de ventanas activas.
    /// Si el ID <c>0x...</c> expiró entre reinicios, intenta emparejar automáticamente por el título guardado en <paramref name="savedLabel"/>.
    /// Devuelve <see langword="null"/> si no existe coincidencia.
    /// </summary>
    public static NLStreamVideoSourceOption? ResolveLinuxWindowInput(
        string? savedInput,
        string? savedLabel,
        IReadOnlyList<NLStreamVideoSourceOption>? currentWindows)
    {
        if (currentWindows is null || currentWindows.Count == 0) return null;

        var windows = currentWindows.Where(w => w.Kind == NLStreamVideoSource.Window).ToList();
        if (windows.Count == 0) return null;

        string cleanInput = savedInput?.Trim() ?? "";
        if (cleanInput.Length > 0)
        {
            NLStreamVideoSourceOption? byId = windows.FirstOrDefault(w =>
                string.Equals(w.Input.Trim(), cleanInput, StringComparison.OrdinalIgnoreCase));
            if (byId is not null)
                return byId;
        }

        string targetTitle = ExtractLinuxWindowTitle(savedLabel);
        if (targetTitle.Length == 0 &&
            cleanInput.Length > 0 &&
            !cleanInput.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            targetTitle = cleanInput;
        }

        if (targetTitle.Length == 0)
            return null;

        return windows.FirstOrDefault(w =>
            string.Equals(ExtractLinuxWindowTitle(w.Label), targetTitle, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(w.Label.Trim(), targetTitle, StringComparison.OrdinalIgnoreCase));
    }

    internal static string ExtractLinuxWindowTitle(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return "";
        string clean = label.Trim();
        const string fallbackTag = "[guardada · no detectada]";
        int tagIndex = clean.IndexOf(fallbackTag, StringComparison.OrdinalIgnoreCase);
        if (tagIndex >= 0)
            clean = clean[..tagIndex].Trim();
        if (clean.Equals("Ventana específica", StringComparison.OrdinalIgnoreCase))
            return "";
        if (clean.StartsWith("Ventana (0x", StringComparison.OrdinalIgnoreCase) && clean.EndsWith(')'))
            return "";
        clean = LinuxWindowIdSuffixRegex.Replace(clean, "").Trim();
        if (clean.Equals("Ventana", StringComparison.OrdinalIgnoreCase))
            return "";
        return clean;
    }

    private static void DiscoverLinuxMonitors(List<NLStreamVideoSourceOption> list)
    {
        string? display = Environment.GetEnvironmentVariable("DISPLAY");
        if (string.IsNullOrWhiteSpace(display)) return;
        string baseDisplay = display.Contains('.') ? display : display + ".0";
        string? output = TryRunProbe("xrandr", ["--listactivemonitors"], 1500);
        if (string.IsNullOrWhiteSpace(output)) return;

        foreach (NLStreamVideoSourceOption monitor in ParseXrandrActiveMonitors(output, baseDisplay))
            list.Add(monitor);
    }

    private static void DiscoverLinuxCameras(List<NLStreamVideoSourceOption> list)
    {
        const string sysRoot = "/sys/class/video4linux";
        if (!Directory.Exists(sysRoot)) return;
        var dirs = Directory.GetDirectories(sysRoot, "video*")
            .OrderBy(d => int.TryParse(Path.GetFileName(d).AsSpan(5), out int n) ? n : int.MaxValue)
            .ToList();

        foreach (string dir in dirs)
        {
            string devName = Path.GetFileName(dir);
            string devPath = "/dev/" + devName;
            if (!File.Exists(devPath)) continue;

            // En UVC Linux, index=0 corresponde al nodo de captura de video y index>0 suele ser metadatos.
            string indexPath = Path.Combine(dir, "index");
            if (File.Exists(indexPath))
            {
                string idx = File.ReadAllText(indexPath).Trim();
                if (!string.Equals(idx, "0", StringComparison.Ordinal)) continue;
            }

            string namePath = Path.Combine(dir, "name");
            string friendly = File.Exists(namePath) ? File.ReadAllText(namePath).Trim() : devName;
            if (string.IsNullOrWhiteSpace(friendly)) friendly = devName;
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Camera,
                devPath,
                $"{friendly} ({devPath})",
                "v4l2"));
        }
    }

    private static void DiscoverLinuxWindows(List<NLStreamVideoSourceOption> list)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"))) return;
        string? output = TryRunProbe("wmctrl", ["-l"], 1200);
        if (string.IsNullOrWhiteSpace(output)) return;
        foreach (string rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            string[] parts = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) continue;
            string winId = parts[0];
            string title = parts[3].Trim();
            if (string.IsNullOrWhiteSpace(title) || !winId.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Window,
                winId,
                $"{title} ({winId})",
                "x11grab · window_id"));
        }
    }

    private static void DiscoverWindowsCameras(List<NLStreamVideoSourceOption> list)
    {
        string ffmpeg = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom ? custom : "ffmpeg";
        string? output = TryRunProbe(ffmpeg, ["-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy"], 2500);
        if (string.IsNullOrWhiteSpace(output)) return;

        var rx = new Regex("\"([^\"]+)\"\\s+\\(video\\)", RegexOptions.IgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in rx.Matches(output))
        {
            string name = m.Groups[1].Value.Trim();
            if (name.Length > 0 && seen.Add(name))
                list.Add(new NLStreamVideoSourceOption(NLStreamVideoSource.Camera, name, name, "dshow · video"));
        }
    }

    private const uint MonitorInfoFlagPrimary = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Win32MonitorInfoEx
    {
        public int cbSize;
        public Win32Rect rcMonitor;
        public Win32Rect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private delegate bool Win32MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref Win32Rect lprcMonitor, IntPtr dwData);
    private delegate bool Win32EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, Win32MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref Win32MonitorInfoEx lpmi);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(Win32EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, [Out] char[] lpString, int nMaxCount);

    private static void DiscoverWindowsMonitors(List<NLStreamVideoSourceOption> list)
    {
        int index = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref Win32Rect _, IntPtr _) =>
        {
            var info = new Win32MonitorInfoEx { cbSize = Marshal.SizeOf<Win32MonitorInfoEx>() };
            if (!GetMonitorInfoW(hMonitor, ref info))
                return true;

            int x = info.rcMonitor.Left;
            int y = info.rcMonitor.Top;
            int w = info.rcMonitor.Right - info.rcMonitor.Left;
            int h = info.rcMonitor.Bottom - info.rcMonitor.Top;
            if (w is < 2 or > 16384 || h is < 2 or > 16384)
                return true;

            index++;
            bool primary = (info.dwFlags & MonitorInfoFlagPrimary) != 0;
            string deviceName = string.IsNullOrWhiteSpace(info.szDevice)
                ? $"Monitor {index}"
                : info.szDevice.TrimStart('\\', '.');
            if (string.IsNullOrWhiteSpace(deviceName))
                deviceName = $"Monitor {index}";

            string spec = $"desktop:{Fmt(x)},{Fmt(y)},{Fmt(w)},{Fmt(h)}";
            string primaryTag = primary ? " · Principal" : "";
            list.Add(new NLStreamVideoSourceOption(
                NLStreamVideoSource.Desktop,
                spec,
                $"Monitor {index} ({deviceName} · {w}×{h}{primaryTag})",
                $"gdigrab · {w}×{h} @ {x},{y}"));
            return true;
        }, IntPtr.Zero);
    }

    private static bool IsSafeDiscoveredWindowTitle(string title) =>
        title.Length is > 0 and <= 500 &&
        !title.StartsWith('-') &&
        !title.Any(char.IsControl);

    private static void DiscoverWindowsWindows(List<NLStreamVideoSourceOption> list)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int added = 0;
        try
        {
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                int len = GetWindowTextLengthW(hWnd);
                if (len <= 0 || len > 500)
                    return true;

                char[] buffer = new char[len + 1];
                int copied = GetWindowTextW(hWnd, buffer, buffer.Length);
                if (copied <= 0)
                    return true;

                string title = new string(buffer, 0, copied).Trim();
                if (!IsSafeDiscoveredWindowTitle(title) || !seen.Add(title))
                    return true;

                list.Add(new NLStreamVideoSourceOption(NLStreamVideoSource.Window, title, title, "gdigrab · title"));
                added++;
                return true;
            }, IntPtr.Zero);
        }
        catch
        {
            // Fallback a Process.GetProcesses() abajo si EnumWindows no está disponible.
        }

        if (added > 0)
            return;

        foreach (Process p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle == IntPtr.Zero) continue;
                string title = p.MainWindowTitle?.Trim() ?? "";
                if (!IsSafeDiscoveredWindowTitle(title) || !seen.Add(title)) continue;
                list.Add(new NLStreamVideoSourceOption(NLStreamVideoSource.Window, title, title, "gdigrab · title"));
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    private static void DiscoverMacAvFoundationDevices(List<NLStreamVideoSourceOption> list)
    {
        string ffmpeg = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom ? custom : "ffmpeg";
        string? output = TryRunProbe(ffmpeg, ["-hide_banner", "-list_devices", "true", "-f", "avfoundation", "-i", ""], 2500);
        if (string.IsNullOrWhiteSpace(output)) return;

        bool inVideo = false;
        var rx = new Regex(@"\[(\d+)\]\s+(.+)$");
        foreach (string rawLine in output.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Contains("AVFoundation video devices:", StringComparison.OrdinalIgnoreCase)) { inVideo = true; continue; }
            if (line.Contains("AVFoundation audio devices:", StringComparison.OrdinalIgnoreCase)) { inVideo = false; continue; }
            if (!inVideo) continue;
            Match m = rx.Match(line);
            if (!m.Success) continue;
            string idx = m.Groups[1].Value.Trim();
            string name = m.Groups[2].Value.Trim();
            bool isScreen = name.Contains("Capture screen", StringComparison.OrdinalIgnoreCase);
            list.Add(new NLStreamVideoSourceOption(
                isScreen ? NLStreamVideoSource.Desktop : NLStreamVideoSource.Camera,
                idx,
                $"{name} [{idx}]",
                "avfoundation"));
        }
    }

    private static string? TryRunProbe(string fileName, string[] args, int timeoutMs, bool forceCLocale = false)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            if (forceCLocale)
            {
                psi.Environment["LC_ALL"] = "C";
                psi.Environment["LANG"] = "C";
            }
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            using Process? proc = Process.Start(psi);
            if (proc is null) return null;
            Task<string> stdout = proc.StandardOutput.ReadToEndAsync();
            Task<string> stderr = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(timeoutMs))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return null;
            }
            string combined = stdout.GetAwaiter().GetResult() + "\n" + stderr.GetAwaiter().GetResult();
            return combined;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Descubre dispositivos de audio disponibles (monitores de salida del sistema y micrófonos)
    /// en Linux (PulseAudio/PipeWire via pactl), Windows (dshow) y macOS (AVFoundation).
    /// Nunca lanza excepciones.
    /// </summary>
    public static IReadOnlyList<NLStreamAudioSourceOption> DiscoverAudioSources()
    {
        var list = new List<NLStreamAudioSourceOption>();
        try
        {
            if (OperatingSystem.IsLinux())
            {
                string? defaultSink = TryRunProbe("pactl", ["get-default-sink"], 1200, forceCLocale: true)?.Trim();
                string? defaultSource = TryRunProbe("pactl", ["get-default-source"], 1200, forceCLocale: true)?.Trim();
                string? output = TryRunProbe("pactl", ["list", "sources"], 1800, forceCLocale: true);
                list.AddRange(ParsePactlSources(output, defaultSink, defaultSource));
            }
            else if (OperatingSystem.IsWindows())
            {
                list.Add(new NLStreamAudioSourceOption(
                    "",
                    "Automático (Teléfono en VisionEngine / Audio del PC)",
                    "Selección inteligente de audio",
                    IsMonitor: true,
                    IsRunning: true,
                    IsDefaultSinkMonitor: true));
                list.Add(new NLStreamAudioSourceOption(
                    VisionEngineAudioDevice,
                    "Audio del teléfono (VisionEngine)",
                    "Audio interno directo desde VisionEngine",
                    IsMonitor: true));
                list.Add(new NLStreamAudioSourceOption(
                    WindowsLoopbackDefaultDevice,
                    "Audio del sistema (Predeterminado de Windows)",
                    "WASAPI Loopback · todo el sonido del PC",
                    IsMonitor: true,
                    IsRunning: true));
                list.Add(new NLStreamAudioSourceOption(
                    WindowsMicDefaultDevice,
                    "Micrófono predeterminado de Windows",
                    "WASAPI · entrada predeterminada",
                    IsMonitor: false,
                    IsRunning: true));

                string ffmpeg = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom ? custom : "ffmpeg";
                string? output = TryRunProbe(ffmpeg, ["-hide_banner", "-list_devices", "true", "-f", "dshow", "-i", "dummy"], 2500);
                if (!string.IsNullOrWhiteSpace(output))
                {
                    var rx = new Regex("\"([^\"]+)\"\\s+\\(audio\\)", RegexOptions.IgnoreCase);
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Match m in rx.Matches(output))
                    {
                        string name = m.Groups[1].Value.Trim();
                        if (name.Length > 0 && seen.Add(name))
                            list.Add(new NLStreamAudioSourceOption(name, $"🎙 {name}", "dshow · audio"));
                    }
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                string ffmpeg = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom ? custom : "ffmpeg";
                string? output = TryRunProbe(ffmpeg, ["-hide_banner", "-list_devices", "true", "-f", "avfoundation", "-i", ""], 2500);
                if (!string.IsNullOrWhiteSpace(output))
                {
                    bool inAudio = false;
                    var rx = new Regex(@"\[(\d+)\]\s+(.+)$");
                    foreach (string rawLine in output.Split('\n'))
                    {
                        string line = rawLine.Trim();
                        if (line.Contains("AVFoundation audio devices:", StringComparison.OrdinalIgnoreCase)) { inAudio = true; continue; }
                        if (!inAudio) continue;
                        Match m = rx.Match(line);
                        if (!m.Success) continue;
                        string idx = m.Groups[1].Value.Trim();
                        string name = m.Groups[2].Value.Trim();
                        list.Add(new NLStreamAudioSourceOption(idx, $"🎙 {name} [{idx}]", "avfoundation · audio"));
                    }
                }
            }
        }
        catch
        {
        }

        if (!list.Any(o => string.IsNullOrEmpty(o.DeviceId)))
        {
            list.Add(new NLStreamAudioSourceOption(
                "",
                OperatingSystem.IsLinux() ? "Predeterminado del sistema (default)" : "Sin seleccionar / predeterminado",
                OperatingSystem.IsLinux() ? "pulse · default" : ""));
        }

        return list;
    }

    internal static IReadOnlyList<NLStreamAudioSourceOption> ParsePactlSources(
        string? output,
        string? defaultSink,
        string? defaultSource)
    {
        var parsed = new List<(string Name, string Description, string State)>();
        if (!string.IsNullOrWhiteSpace(output))
        {
            string? name = null;
            string? desc = null;
            string? state = null;
            void Flush()
            {
                if (!string.IsNullOrWhiteSpace(name))
                    parsed.Add((name.Trim(), string.IsNullOrWhiteSpace(desc) ? name.Trim() : desc.Trim(), state?.Trim() ?? ""));
                name = null;
                desc = null;
                state = null;
            }

            foreach (string rawLine in output.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("Source #", StringComparison.OrdinalIgnoreCase))
                {
                    Flush();
                    continue;
                }
                if (line.StartsWith("Name:", StringComparison.OrdinalIgnoreCase))
                    name = line[5..].Trim();
                else if (line.StartsWith("Description:", StringComparison.OrdinalIgnoreCase))
                    desc = line[12..].Trim();
                else if (line.StartsWith("State:", StringComparison.OrdinalIgnoreCase))
                    state = line[6..].Trim();
            }
            Flush();
        }

        string cleanDefaultSink = defaultSink?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        string cleanDefaultSource = defaultSource?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        string defaultSinkMonitor = cleanDefaultSink.Length > 0 ? cleanDefaultSink + ".monitor" : "";

        var items = new List<NLStreamAudioSourceOption>();
        foreach ((string name, string desc, string state) in parsed)
        {
            bool isMonitor = name.EndsWith(".monitor", StringComparison.OrdinalIgnoreCase);
            bool isRunning = string.Equals(state, "RUNNING", StringComparison.OrdinalIgnoreCase);
            bool isDefaultMonitor = defaultSinkMonitor.Length > 0 &&
                string.Equals(name, defaultSinkMonitor, StringComparison.OrdinalIgnoreCase);
            bool isDefSource = cleanDefaultSource.Length > 0 &&
                string.Equals(name, cleanDefaultSource, StringComparison.OrdinalIgnoreCase);

            string cleanDesc = desc.StartsWith("Monitor of ", StringComparison.OrdinalIgnoreCase)
                ? desc[11..].Trim()
                : desc;
            if (cleanDesc.Equals("NOVORA_Microfono_Telefono", StringComparison.OrdinalIgnoreCase))
                cleanDesc = "Micrófono del teléfono (NOVORA)";

            var tags = new List<string>();
            if (isDefaultMonitor) tags.Add("Principal");
            else if (isDefSource && !isMonitor) tags.Add("Predeterminado");
            if (isRunning) tags.Add("Activo");
            string tagText = tags.Count > 0 ? $" ({string.Join(" · ", tags)})" : "";
            string label = $"{cleanDesc}{tagText}";
            string detail = isMonitor
                ? (isRunning ? "Audio del sistema · con señal" : "Audio del sistema")
                : (isRunning ? "Micrófono · activo" : "Micrófono");

            items.Add(new NLStreamAudioSourceOption(
                name,
                label,
                detail,
                IsMonitor: isMonitor,
                IsRunning: isRunning,
                IsDefaultSinkMonitor: isDefaultMonitor));
        }

        var ordered = items
            .OrderByDescending(i => i.IsDefaultSinkMonitor)
            .ThenByDescending(i => i.IsMonitor && i.IsRunning)
            .ThenByDescending(i => i.IsMonitor)
            .ThenByDescending(i => i.IsRunning)
            .ToList();

        ordered.Add(new NLStreamAudioSourceOption(
            "",
            "Predeterminado del sistema",
            "Entrada predeterminada del sistema"));

        return ordered;
    }

    /// <summary>
    /// Graba la fuente de video seleccionada a Matroska (.mkv) mediante ffmpeg.
    /// </summary>
    public async Task<string> StartRecordingAsync(NLStreamSettings settings, string outputDirectory, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_isRecording) throw new InvalidOperationException("Ya hay una grabación en curso.");
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new InvalidOperationException("Indica una carpeta válida para guardar la grabación.");

        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(outputDirectory);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        string unique = Guid.NewGuid().ToString("N")[..4];
        string outputPath = Path.Combine(
            outputDirectory,
            $"NOVORA-rec-{stamp}-{unique}.mkv");

        NLStreamSettings normalized = Normalize(settings, requireRtmpTarget: false);
        StartRecFfmpeg(normalized, outputPath);
        LastRecordingPath = outputPath;
        await Task.CompletedTask;
        return outputPath;
    }

    public async Task StopRecordingAsync()
    {
        Process? process = Interlocked.Exchange(ref _recFfmpeg, null);
        _stoppingRecFfmpeg = true;
        try
        {
            if (process is not null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        await process.StandardInput.WriteLineAsync("q").ConfigureAwait(false);
                        await process.StandardInput.FlushAsync().ConfigureAwait(false);
                        if (!process.WaitForExit(5000)) process.Kill(entireProcessTree: true);
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
                {
                    // El proceso ya terminó o la tubería se cerró entre la comprobación y la escritura.
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            _stoppingRecFfmpeg = false;
            _isRecording = false;
            RecordingChanged?.Invoke(false, LastRecordingPath);
        }
    }

    /// <summary>
    /// Línea de comandos para inspección. La clave se enmascara por defecto.
    /// El proceso real usa ArgumentList, no esta cadena.
    /// </summary>
    public static string BuildFfmpegArguments(NLStreamSettings settings, bool revealKey = false) =>
        BuildFfmpegArgumentsForPlatform(settings, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), revealKey);

    internal static string BuildFfmpegArgumentsForPlatform(
        NLStreamSettings settings,
        bool isWindows,
        bool isMacOs,
        bool revealKey = false)
    {
        NLStreamSettings normalized = Normalize(settings, requireRtmpTarget: true, isLinuxOverride: !isWindows && !isMacOs);
        var args = BuildFfmpegArgumentList(normalized, rawVideo: null, isWindows: isWindows, isMacOs: isMacOs);
        if (!revealKey)
        {
            args[^1] = MaskRtmpUrl(normalized.RtmpUrl);
        }
        return string.Join(' ', args.Select(QuoteForDisplay));
    }

    internal static string MaskRtmpUrl(string rtmpUrl)
    {
        var remote = new Uri(rtmpUrl, UriKind.Absolute);
        string userInfo = string.IsNullOrEmpty(remote.UserInfo) ? "" : "***@";
        string appPath = remote.AbsolutePath.TrimEnd('/');
        string query = string.IsNullOrEmpty(remote.Query) ? "" : "?***";
        return $"{remote.Scheme}://{userInfo}{remote.Authority}{appPath}/***{query}";
    }

    internal static string BuildRtmpTargetUrl(string rtmpUrl, string rtmpKey)
    {
        var remote = new Uri(rtmpUrl, UriKind.Absolute);
        string userInfo = string.IsNullOrEmpty(remote.UserInfo) ? "" : remote.UserInfo + "@";
        string appPath = remote.AbsolutePath.TrimEnd('/');
        string key = rtmpKey.TrimStart('/');
        string query = remote.Query;
        if (!string.IsNullOrEmpty(query) && key.Contains('?', StringComparison.Ordinal))
            query = "&" + query.TrimStart('?');
        return $"{remote.Scheme}://{userInfo}{remote.Authority}{appPath}/{key}{query}";
    }

    public static string BuildFfmpegRecordingArguments(NLStreamSettings settings, string outputPath)
    {
        var args = BuildFfmpegRecordingArgumentList(settings, outputPath);
        return string.Join(' ', args.Select(QuoteForDisplay));
    }

    private sealed record RawVideoInputSpec(int Width, int Height, string EndpointUrl);
    private sealed record RawAudioInputSpec(int SampleRate, int Channels, string EndpointUrl);

    internal static bool IsManagedWindowsAudioDevice(string? deviceId, bool isMicrophone)
    {
        string clean = deviceId?.Trim() ?? "";
        if (clean.Length == 0)
            return true;
        if (!isMicrophone && string.Equals(clean, VisionEngineAudioDevice, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!isMicrophone && clean.StartsWith(WindowsLoopbackPrefix, StringComparison.OrdinalIgnoreCase))
            return true;
        if (isMicrophone && clean.StartsWith(WindowsMicPrefix, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static string DescribeManagedAudioEndpoint(NLStreamSettings s, string? deviceId, bool isMicrophone)
    {
        string clean = deviceId?.Trim() ?? "";
        if (isMicrophone)
        {
            if (clean.Length == 0 || string.Equals(clean, WindowsMicDefaultDevice, StringComparison.OrdinalIgnoreCase))
                return "wasapi://capture/default";
            return "wasapi://capture/device";
        }
        if (string.Equals(clean, VisionEngineAudioDevice, StringComparison.OrdinalIgnoreCase) ||
            (clean.Length == 0 && s.VideoSource == NLStreamVideoSource.VisionEngine))
            return "visionengine://audio";
        if (clean.Length == 0 || string.Equals(clean, WindowsLoopbackDefaultDevice, StringComparison.OrdinalIgnoreCase))
            return "wasapi://loopback/default";
        return "wasapi://loopback/device";
    }

    private static List<string> BuildFfmpegArgumentList(
        NLStreamSettings input,
        RawVideoInputSpec? rawVideo = null,
        IReadOnlyList<RawAudioInputSpec?>? rawAudios = null,
        bool? isWindows = null,
        bool? isMacOs = null)
    {
        bool win = isWindows ?? OperatingSystem.IsWindows();
        bool mac = isMacOs ?? OperatingSystem.IsMacOS();
        NLStreamSettings s = Normalize(input, requireRtmpTarget: true, isLinuxOverride: !win && !mac);
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "info", "-stats"
        };

        bool usesFrameProvider = UsesFrameProvider(s, isLinuxOverride: !win && !mac, isWaylandOverride: null);
        int audioInputs = AppendVideoAndAudioInputs(args, s, rawVideo, rawAudios, win, mac);
        AppendEncodingArguments(args, s, audioInputs, usesFrameProvider, isLiveRtmp: true);
        args.AddRange(["-f", "flv", BuildRtmpTargetUrl(s.RtmpUrl, s.RtmpKey)]);
        return args;
    }

    private static List<string> BuildFfmpegRecordingArgumentList(
        NLStreamSettings input,
        string outputPath,
        RawVideoInputSpec? rawVideo = null,
        IReadOnlyList<RawAudioInputSpec?>? rawAudios = null,
        bool? isWindows = null,
        bool? isMacOs = null)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
            throw new InvalidOperationException("La ruta de salida de grabación no es válida.");
        bool win = isWindows ?? OperatingSystem.IsWindows();
        bool mac = isMacOs ?? OperatingSystem.IsMacOS();
        NLStreamSettings s = Normalize(input, requireRtmpTarget: false, isLinuxOverride: !win && !mac);
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "info", "-stats", "-n"
        };

        bool usesFrameProvider = UsesFrameProvider(s, isLinuxOverride: !win && !mac, isWaylandOverride: null);
        int audioInputs = AppendVideoAndAudioInputs(args, s, rawVideo, rawAudios, win, mac);
        AppendEncodingArguments(args, s, audioInputs, usesFrameProvider, isLiveRtmp: false);
        args.AddRange(["-f", "matroska", outputPath]);
        return args;
    }

    private static int AppendVideoAndAudioInputs(
        List<string> args,
        NLStreamSettings s,
        RawVideoInputSpec? rawVideo,
        IReadOnlyList<RawAudioInputSpec?>? rawAudios,
        bool isWindows,
        bool isMacOs)
    {
        bool macAudioMuxedInVideo = false;
        bool isLinux = !isWindows && !isMacOs;

        if (UsesFrameProvider(s, isLinuxOverride: isLinux, isWaylandOverride: null))
        {
            int w = rawVideo?.Width ?? 1280;
            int h = rawVideo?.Height ?? 720;
            string defaultEndpoint = s.VideoSource == NLStreamVideoSource.VisionEngine
                ? "visionengine://live"
                : string.Equals(s.VideoSourceInput, WaylandPortalWindowInput, StringComparison.OrdinalIgnoreCase)
                    ? "wayland-portal://live/window"
                    : "wayland-portal://live/monitor";
            string endpoint = rawVideo?.EndpointUrl ?? defaultEndpoint;
            args.AddRange([
                "-use_wallclock_as_timestamps", "1",
                "-f", "rawvideo",
                "-pixel_format", "rgba",
                "-video_size", $"{w}x{h}",
                "-framerate", Fmt(s.Fps),
                "-i", endpoint
            ]);
        }
        else switch (s.VideoSource)
        {
            case NLStreamVideoSource.VisionEngine:
            {
                int w = rawVideo?.Width ?? 1280;
                int h = rawVideo?.Height ?? 720;
                string endpoint = rawVideo?.EndpointUrl ?? "visionengine://live";
                args.AddRange([
                    "-use_wallclock_as_timestamps", "1",
                    "-f", "rawvideo",
                    "-pixel_format", "rgba",
                    "-video_size", $"{w}x{h}",
                    "-framerate", Fmt(s.Fps),
                    "-i", endpoint
                ]);
                break;
            }

            case NLStreamVideoSource.Window:
            {
                if (isWindows)
                {
                    args.AddRange(["-f", "gdigrab", "-framerate", Fmt(s.Fps), "-draw_mouse", "1", "-i", "title=" + s.VideoSourceInput]);
                }
                else if (isMacOs)
                {
                    throw new PlatformNotSupportedException(
                        "En macOS usa Pantalla completa, VisionEngine, Cámara o OBS WebSocket para capturar ventanas.");
                }
                else
                {
                    string display = ResolveLinuxX11Display();
                    args.AddRange(["-f", "x11grab", "-framerate", Fmt(s.Fps), "-window_id", s.VideoSourceInput, "-i", display]);
                }
                break;
            }

            case NLStreamVideoSource.Camera:
            {
                if (isWindows)
                {
                    string device = s.VideoSourceInput.StartsWith("video=", StringComparison.OrdinalIgnoreCase)
                        ? s.VideoSourceInput
                        : "video=" + s.VideoSourceInput;
                    args.AddRange(["-f", "dshow", "-framerate", Fmt(s.Fps), "-i", device]);
                }
                else if (isMacOs)
                {
                    string audioInput = s.AudioEnabled
                        ? (string.IsNullOrWhiteSpace(s.AudioDevice) ? "0" : s.AudioDevice.Trim())
                        : "none";
                    string videoIndex = string.IsNullOrWhiteSpace(s.VideoSourceInput) ? "0" : s.VideoSourceInput;
                    args.AddRange(["-f", "avfoundation", "-framerate", Fmt(s.Fps), "-i", $"{videoIndex}:{audioInput}"]);
                    macAudioMuxedInVideo = true;
                }
                else
                {
                    string device = string.IsNullOrWhiteSpace(s.VideoSourceInput) ? "/dev/video0" : s.VideoSourceInput;
                    args.AddRange(["-use_wallclock_as_timestamps", "1", "-f", "v4l2", "-framerate", Fmt(s.Fps), "-i", device]);
                }
                break;
            }

            case NLStreamVideoSource.Custom:
            {
                bool isLocalFile = !s.VideoSourceInput.Contains("://", StringComparison.Ordinal);
                if (isLocalFile) args.Add("-re");
                args.AddRange(["-i", s.VideoSourceInput]);
                break;
            }

            default: // NLStreamVideoSource.Desktop
            {
                if (isWindows)
                {
                    AppendWindowsDesktopGdigrabInput(args, s.Fps, s.VideoSourceInput);
                }
                else if (isMacOs)
                {
                    string audioInput = s.AudioEnabled
                        ? (string.IsNullOrWhiteSpace(s.AudioDevice) ? "0" : s.AudioDevice.Trim())
                        : "none";
                    string screenIndex = string.IsNullOrWhiteSpace(s.VideoSourceInput) ? "1" : s.VideoSourceInput;
                    args.AddRange(["-f", "avfoundation", "-framerate", Fmt(s.Fps), "-capture_cursor", "1", "-i", $"{screenIndex}:{audioInput}"]);
                    macAudioMuxedInVideo = true;
                }
                else
                {
                    string inputSpec = s.VideoSourceInput;
                    string? videoSize = null;
                    string display;
                    if (!string.IsNullOrWhiteSpace(inputSpec))
                    {
                        int pipe = inputSpec.IndexOf('|');
                        if (pipe > 0 && pipe < inputSpec.Length - 1)
                        {
                            display = NormalizeLinuxX11DisplaySpec(inputSpec[..pipe].Trim());
                            videoSize = inputSpec[(pipe + 1)..].Trim();
                        }
                        else
                        {
                            display = NormalizeLinuxX11DisplaySpec(inputSpec);
                        }
                    }
                    else
                    {
                        display = ResolveLinuxX11Display();
                    }

                    args.AddRange(["-f", "x11grab", "-framerate", Fmt(s.Fps)]);
                    if (!string.IsNullOrWhiteSpace(videoSize))
                    {
                        if (!IsValidVideoSize(videoSize))
                            throw new InvalidOperationException("El tamaño de video debe tener el formato ANCHOxALTO (por ejemplo 1920x1080).");
                        args.AddRange(["-video_size", videoSize]);
                    }
                    args.AddRange(["-i", display]);
                }
                break;
            }
        }

        var requestedAudioSlots = new List<(string DeviceId, bool IsMicrophone)>();
        if (s.AudioEnabled && !macAudioMuxedInVideo)
            requestedAudioSlots.Add((s.AudioDevice, false));
        if (s.MicrophoneEnabled)
            requestedAudioSlots.Add((s.MicrophoneDevice, true));

        int addedAudioInputs = macAudioMuxedInVideo && s.AudioEnabled ? 1 : 0;
        var seenAudioDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool usesProvider = UsesFrameProvider(s, isLinuxOverride: isLinux, isWaylandOverride: null);

        for (int slotIndex = 0; slotIndex < requestedAudioSlots.Count; slotIndex++)
        {
            (string rawAudioDevice, bool isMicrophone) = requestedAudioSlots[slotIndex];
            RawAudioInputSpec? rawAudio = rawAudios is not null && slotIndex < rawAudios.Count
                ? rawAudios[slotIndex]
                : null;

            if (rawAudio is not null)
            {
                string dedupKey = $"raw:{rawAudio.EndpointUrl}";
                if (!seenAudioDevices.Add(dedupKey)) continue;
                // RawAudioLoopbackFeed ya entrega PCM16LE 48 kHz en tiempo real continuo desde PTS 0;
                // no usar -use_wallclock_as_timestamps 1 aquí porque genera PTS epoch (~1.8e9 s) que
                // hace que aresample=async=1:first_pts=0 rellene el stream con silencio.
                args.AddRange([
                    "-f", "s16le",
                    "-ar", Fmt(rawAudio.SampleRate),
                    "-ac", Fmt(rawAudio.Channels),
                    "-i", rawAudio.EndpointUrl
                ]);
                addedAudioInputs++;
                continue;
            }

            if (isWindows)
            {
                if (IsManagedWindowsAudioDevice(rawAudioDevice, isMicrophone))
                {
                    string endpoint = DescribeManagedAudioEndpoint(s, rawAudioDevice, isMicrophone);
                    string dedupKey = $"win-managed:{(isMicrophone ? "mic" : "sys")}:{rawAudioDevice.Trim()}";
                    if (!seenAudioDevices.Add(dedupKey)) continue;
                    args.AddRange([
                        "-f", "s16le",
                        "-ar", "48000",
                        "-ac", "2",
                        "-i", endpoint
                    ]);
                    addedAudioInputs++;
                    continue;
                }

                string device = rawAudioDevice.StartsWith("audio=", StringComparison.OrdinalIgnoreCase)
                    ? rawAudioDevice
                    : "audio=" + rawAudioDevice;
                if (!seenAudioDevices.Add(device)) continue;
                args.AddRange(["-f", "dshow", "-i", device]);
                addedAudioInputs++;
            }
            else if (isMacOs)
            {
                string audioInput = string.IsNullOrWhiteSpace(rawAudioDevice) ? "0" : rawAudioDevice.Trim();
                if (!seenAudioDevices.Add(audioInput)) continue;
                args.AddRange(["-f", "avfoundation", "-i", $":{audioInput}"]);
                addedAudioInputs++;
            }
            else
            {
                string device = string.IsNullOrWhiteSpace(rawAudioDevice) ? "default" : rawAudioDevice;
                if (!seenAudioDevices.Add(device)) continue;
                bool videoUsesWallclock =
                    !usesProvider &&
                    s.VideoSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Window;
                args.AddRange(["-f", "pulse"]);
                // pulse usa timestamps de reloj Unix (-wallclock 1) por defecto; con rawvideo/v4l2/archivos (PTS desde 0)
                // provoca un salto de décadas en FLV/RTMP y el servidor cierra el socket (EPIPE / código 224).
                if (!videoUsesWallclock)
                    args.AddRange(["-wallclock", "0"]);
                args.AddRange(["-i", device]);
                addedAudioInputs++;
            }
        }

        return addedAudioInputs;
    }

    private static readonly Regex WindowsMonitorSpecPattern = new(
        @"^(?:desktop|monitor):(?<x>[+-]?\d+),(?<y>[+-]?\d+),(?<w>\d+),(?<h>\d+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex LinuxX11OffsetPattern = new(
        @"^(?<display>[^+\s]+)\+(?<x>[+-]?\d+),(?<y>[+-]?\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static bool IsWindowsMonitorSpecPrefix(string? spec) =>
        !string.IsNullOrWhiteSpace(spec) &&
        (spec.StartsWith("desktop:", StringComparison.OrdinalIgnoreCase) ||
         spec.StartsWith("monitor:", StringComparison.OrdinalIgnoreCase));

    internal static bool TryParseWindowsMonitorSpec(
        string? spec,
        out int offsetX,
        out int offsetY,
        out int width,
        out int height)
    {
        offsetX = offsetY = width = height = 0;
        if (string.IsNullOrWhiteSpace(spec))
            return false;

        Match m = WindowsMonitorSpecPattern.Match(spec.Trim());
        if (!m.Success)
            return false;

        if (!int.TryParse(m.Groups["x"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out offsetX) ||
            !int.TryParse(m.Groups["y"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out offsetY) ||
            !int.TryParse(m.Groups["w"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out width) ||
            !int.TryParse(m.Groups["h"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out height))
            return false;

        return offsetX is >= -32768 and <= 32768 &&
               offsetY is >= -32768 and <= 32768 &&
               width is >= 2 and <= 16384 &&
               height is >= 2 and <= 16384;
    }

    private static void AppendWindowsDesktopGdigrabInput(List<string> args, int fps, string videoSourceInput)
    {
        string clean = videoSourceInput?.Trim() ?? "";
        if (clean.Length == 0 || string.Equals(clean, "desktop", StringComparison.OrdinalIgnoreCase))
        {
            args.AddRange(["-f", "gdigrab", "-framerate", Fmt(fps), "-draw_mouse", "1", "-i", "desktop"]);
            return;
        }

        if (TryParseWindowsMonitorSpec(clean, out int offsetX, out int offsetY, out int width, out int height))
        {
            args.AddRange([
                "-f", "gdigrab",
                "-framerate", Fmt(fps),
                "-draw_mouse", "1",
                "-offset_x", Fmt(offsetX),
                "-offset_y", Fmt(offsetY),
                "-video_size", $"{Fmt(width)}x{Fmt(height)}",
                "-i", "desktop"
            ]);
            return;
        }

        throw new InvalidOperationException(
            "El objetivo de pantalla en Windows debe ser 'desktop' o un monitor con formato 'desktop:X,Y,ANCHO,ALTO' (por ejemplo desktop:0,0,1920,1080).");
    }

    internal static string NormalizeLinuxX11DisplaySpec(string display)
    {
        string clean = display.Trim();
        Match m = LinuxX11OffsetPattern.Match(clean);
        if (!m.Success)
            return clean;
        if (int.TryParse(m.Groups["x"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x) &&
            int.TryParse(m.Groups["y"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int y))
        {
            return $"{m.Groups["display"].Value}+{Fmt(x)},{Fmt(y)}";
        }
        return clean;
    }

    internal static bool IsSafeRecordingDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return true;
        string clean = directory.Trim();
        if (clean.Length > 500 || clean.StartsWith('-')) return false;
        if (clean.Any(char.IsControl)) return false;
        char[] invalidChars = Path.GetInvalidPathChars();
        if (clean.IndexOfAny(invalidChars) >= 0) return false;
        return true;
    }

    internal static string SanitizeLoadedRecordingDirectory(string? directory)
    {
        string clean = directory?.Trim() ?? "";
        return IsSafeRecordingDirectory(clean) ? clean : "";
    }

    internal static NLStreamSettings ResolveRuntimeVideoSource(
        NLStreamSettings normalized,
        IReadOnlyList<NLStreamVideoSourceOption>? linuxWindowsOverride = null,
        bool? isLinuxOverride = null)
    {
        bool isLinux = isLinuxOverride ?? OperatingSystem.IsLinux();
        if (!isLinux || normalized.VideoSource != NLStreamVideoSource.Window ||
            UsesFrameProvider(normalized, isLinuxOverride: true, isWaylandOverride: null))
            return normalized;

        IReadOnlyList<NLStreamVideoSourceOption> windows;
        if (linuxWindowsOverride is not null)
        {
            windows = linuxWindowsOverride;
        }
        else
        {
            var discovered = new List<NLStreamVideoSourceOption>();
            DiscoverLinuxWindows(discovered);
            if (discovered.Count == 0)
                return normalized; // wmctrl no disponible o sin listado; no bloquear entrada manual.
            windows = discovered;
        }

        NLStreamVideoSourceOption? resolved = ResolveLinuxWindowInput(
            normalized.VideoSourceInput,
            normalized.VideoSourceLabel,
            windows);
        if (resolved is null)
        {
            throw new InvalidOperationException(
                "La ventana X11 seleccionada ya no existe (el window_id expiró). Pulsa Detectar y elige una ventana activa.");
        }

        if (string.Equals(resolved.Input, normalized.VideoSourceInput, StringComparison.OrdinalIgnoreCase))
            return normalized;

        return normalized with
        {
            VideoSourceInput = resolved.Input,
            VideoSourceLabel = resolved.Label
        };
    }

    private static string ResolveLinuxX11Display()
    {
        string? display = Environment.GetEnvironmentVariable("DISPLAY");
        if (string.IsNullOrWhiteSpace(display))
        {
            if (IsWaylandSession())
            {
                throw new PlatformNotSupportedException(
                    "En sesiones Wayland puras sin XWayland, selecciona la fuente Portal Wayland, VisionEngine, Cámara, Fuente personalizada o usa el modo OBS WebSocket (PipeWire).");
            }
            display = ":0";
        }
        if (!display.Contains('.')) display += ".0";
        return display;
    }

    private static void AppendEncodingArguments(
        List<string> args,
        NLStreamSettings s,
        int audioInputs,
        bool usesFrameProvider,
        bool isLiveRtmp)
    {
        if (audioInputs >= 2)
        {
            // Mezcla simultánea de salida (audio del sistema) + entrada (micrófono) normalizando deriva/silencios.
            args.AddRange([
                "-filter_complex", "[1:a]aresample=async=1:first_pts=0[a1];[2:a]aresample=async=1:first_pts=0[a2];[a1][a2]amix=inputs=2:duration=longest:dropout_transition=2:normalize=0[aout]",
                "-map", "0:v:0",
                "-map", "[aout]"
            ]);
        }

        string encoder = s.Encoder == "auto" ? "libx264" : s.Encoder;
        args.AddRange(["-c:v", encoder]);
        switch (encoder)
        {
            case "h264_nvenc":
                args.AddRange(["-preset", MapPreset(encoder, s.Preset), "-rc", "cbr"]);
                break;
            case "h264_qsv":
                args.AddRange(["-preset", MapPreset(encoder, s.Preset)]);
                break;
            case "h264_amf":
                args.AddRange(["-quality", MapPreset(encoder, s.Preset)]);
                break;
            default:
                args.AddRange(["-preset", MapPreset(encoder, s.Preset)]);
                if (s.LowLatency && !string.Equals(s.Tune, "none", StringComparison.OrdinalIgnoreCase))
                    args.AddRange(["-tune", s.Tune]);
                break;
        }

        if (!string.IsNullOrWhiteSpace(s.VideoFilter))
            args.AddRange(["-vf", s.VideoFilter.Trim()]);
        args.AddRange(["-pix_fmt", s.PixelFormat, "-g", Fmt(s.Fps * s.KeyframeSeconds)]);
        if (usesFrameProvider)
            args.AddRange(["-fps_mode", "cfr", "-r", Fmt(s.Fps)]);

        if (audioInputs > 0)
        {
            if (audioInputs == 1)
                args.AddRange(["-af", "aresample=async=1:first_pts=0"]);
            args.AddRange(["-c:a", "aac", "-b:a", Fmt(s.AudioBitrateKbps) + "k", "-ar", "48000", "-ac", "2"]);
        }

        args.AddRange(["-b:v", Fmt(s.BitrateKbps) + "k", "-maxrate", Fmt(s.BitrateKbps) + "k",
            "-bufsize", Fmt(s.BitrateKbps * 2) + "k", "-max_muxing_queue_size", "1024"]);

        if (isLiveRtmp)
        {
            // Evita que una fuente de audio en reposo (p. ej. monitor PipeWire sin sonido) congele el muxer FLV
            // durante 10 s y provoque que el servidor RTMP cierre el socket (EPIPE / código 224).
            args.AddRange(["-max_interleave_delta", "500000", "-flvflags", "no_duration_filesize"]);
        }
    }

    private static readonly Regex VideoSizePattern = new(
        @"^\d+x\d+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SafeVideoFilterPattern = new(
        @"^[A-Za-z0-9_:,=.+\-*/() ]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex BlockedVideoFilterNamePattern = new(
        @"(?i)(?:^|[\s,])(a?movie|a?sendcmd|a?zmq|subtitles|ass|drawtext|frei0r|ladspa|lv2|lut3d|program_opencl|openclsrc)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal static bool IsValidVideoSize(string? videoSize)
    {
        if (string.IsNullOrWhiteSpace(videoSize) || !VideoSizePattern.IsMatch(videoSize))
            return false;
        int x = videoSize.IndexOf('x');
        return int.TryParse(videoSize.AsSpan(0, x), NumberStyles.None, CultureInfo.InvariantCulture, out int w) &&
               int.TryParse(videoSize.AsSpan(x + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int h) &&
               w is >= 2 and <= 16384 &&
               h is >= 2 and <= 16384;
    }

    internal static string ValidateObsHost(string? host)
    {
        string clean = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
        if (clean.StartsWith('[') && clean.EndsWith(']') && clean.Length > 2)
            clean = clean[1..^1];
        if (clean.Length is 0 or > 253 || clean.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new InvalidOperationException("El host de OBS no es válido.");
        UriHostNameType hostType = Uri.CheckHostName(clean);
        if (hostType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            throw new InvalidOperationException("El host de OBS debe ser un nombre DNS o una dirección IPv4/IPv6 válida.");
        return clean;
    }

    internal static Uri BuildObsWebSocketUri(string host, int port)
    {
        string cleanHost = ValidateObsHost(host);
        string formattedHost = Uri.CheckHostName(cleanHost) == UriHostNameType.IPv6
            ? $"[{cleanHost}]"
            : cleanHost;
        return new Uri($"ws://{formattedHost}:{port}");
    }

    internal static NLStreamSettings ValidateForPersistence(NLStreamSettings input) =>
        Normalize(input, requireRtmpTarget: false, requireSourceInput: false);

    private static NLStreamSettings Normalize(
        NLStreamSettings input,
        bool requireRtmpTarget = true,
        bool requireSourceInput = true,
        bool? isLinuxOverride = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool isLinux = isLinuxOverride ?? OperatingSystem.IsLinux();
        var s = new NLStreamSettings
        {
            Mode = input.Mode,
            VideoSource = Enum.IsDefined(typeof(NLStreamVideoSource), input.VideoSource)
                ? input.VideoSource
                : NLStreamVideoSource.Desktop,
            VideoSourceInput = input.VideoSourceInput?.Trim() ?? "",
            VideoSourceLabel = input.VideoSourceLabel?.Trim() ?? "",
            DualScreenEnabled = input.DualScreenEnabled,
            SecondaryVideoSource = Enum.IsDefined(typeof(NLStreamVideoSource), input.SecondaryVideoSource)
                ? input.SecondaryVideoSource
                : NLStreamVideoSource.Desktop,
            SecondaryVideoSourceInput = input.SecondaryVideoSourceInput?.Trim() ?? "",
            SecondaryVideoSourceLabel = input.SecondaryVideoSourceLabel?.Trim() ?? "",
            DualScreenLayout = Pick(input.DualScreenLayout, new[]
            {
                ("side-by-side", "side-by-side"), ("pip-br", "pip-br"),
                ("pip-bl", "pip-bl"), ("top-bottom", "top-bottom")
            }, "side-by-side"),
            DualScreenPipScalePercent = Math.Clamp(input.DualScreenPipScalePercent, 15, 50),
            RtmpUrl = input.RtmpUrl?.Trim() ?? "",
            RtmpKey = input.RtmpKey?.Trim() ?? "",
            BitrateKbps = input.BitrateKbps,
            Fps = input.Fps,
            ObsHost = ValidateObsHost(input.ObsHost),
            ObsPort = input.ObsPort,
            ObsPassword = input.ObsPassword ?? "",
            ObsScene = input.ObsScene?.Trim() ?? "",
            Encoder = Pick(input.Encoder, new[]
            {
                ("auto", "auto"), ("libx264", "libx264"), ("x264", "libx264"),
                ("h264_nvenc", "h264_nvenc"), ("nvenc", "h264_nvenc"),
                ("h264_qsv", "h264_qsv"), ("qsv", "h264_qsv"),
                ("h264_amf", "h264_amf"), ("amf", "h264_amf")
            }, "auto"),
            Preset = input.Preset?.Trim().ToLowerInvariant() ?? "veryfast",
            Tune = Pick(input.Tune, new[]
            {
                ("zerolatency", "zerolatency"), ("film", "film"), ("animation", "animation"),
                ("grain", "grain"), ("stillimage", "stillimage"), ("fastdecode", "fastdecode"), ("none", "none")
            }, "zerolatency"),
            KeyframeSeconds = input.KeyframeSeconds,
            AudioEnabled = input.AudioEnabled,
            AudioBitrateKbps = input.AudioBitrateKbps,
            AudioDevice = input.AudioDevice?.Trim() ?? "",
            MicrophoneEnabled = input.MicrophoneEnabled,
            MicrophoneDevice = input.MicrophoneDevice?.Trim() ?? "",
            VideoFilter = input.VideoFilter?.Trim() ?? "",
            PixelFormat = Pick(input.PixelFormat, new[]
            {
                ("yuv420p", "yuv420p"), ("nv12", "nv12"), ("yuv422p", "yuv422p")
            }, "yuv420p"),
            LowLatency = input.LowLatency,
            RecordingDirectory = input.RecordingDirectory?.Trim() ?? ""
        };

        if (s.VideoSourceInput.Length > 500 || s.VideoSourceInput.Any(c => c is '\r' or '\n' or '\0'))
            throw new InvalidOperationException("La fuente de video contiene caracteres no válidos o es demasiado larga.");
        if (s.VideoSourceInput.StartsWith('-'))
            throw new InvalidOperationException("La fuente de video no puede empezar con '-'.");

        if (s.VideoSource == NLStreamVideoSource.Desktop)
        {
            if (IsWindowsMonitorSpecPrefix(s.VideoSourceInput) &&
                !TryParseWindowsMonitorSpec(s.VideoSourceInput, out _, out _, out _, out _))
            {
                throw new InvalidOperationException("La geometría del monitor debe tener el formato desktop:X,Y,ANCHO,ALTO con valores enteros válidos.");
            }

            if (s.VideoSourceInput.Contains('|', StringComparison.Ordinal))
            {
                int pipe = s.VideoSourceInput.IndexOf('|');
                string displayPart = s.VideoSourceInput[..pipe].Trim();
                string sizePart = s.VideoSourceInput[(pipe + 1)..].Trim();
                if (string.IsNullOrEmpty(displayPart) || displayPart.StartsWith('-') || !IsValidVideoSize(sizePart))
                    throw new InvalidOperationException("El tamaño de video debe tener el formato ANCHOxALTO (por ejemplo 1920x1080).");
            }
        }

        if (requireSourceInput && (s.Mode == NLStreamMode.Rtmp || !requireRtmpTarget))
        {
            if (s.VideoSource == NLStreamVideoSource.Window && s.VideoSourceInput.Length == 0)
                throw new InvalidOperationException("Indica el título o ID de la ventana a capturar.");
            if (s.VideoSource == NLStreamVideoSource.Custom && s.VideoSourceInput.Length == 0)
                throw new InvalidOperationException("Indica la URL o ruta de la fuente de video personalizada.");
            if (s.VideoSource == NLStreamVideoSource.Camera && s.VideoSourceInput.Length == 0 && !isLinux)
                throw new InvalidOperationException("Selecciona o escribe el dispositivo de cámara / capturadora.");
        }

        if (requireRtmpTarget && s.Mode == NLStreamMode.Rtmp)
        {
            if (!Uri.TryCreate(s.RtmpUrl, UriKind.Absolute, out Uri? uri) ||
                uri.Scheme is not ("rtmp" or "rtmps") ||
                string.IsNullOrWhiteSpace(uri.Host))
                throw new InvalidOperationException("La URL RTMP debe usar rtmp:// o rtmps:// con un host válido.");
            if (s.RtmpKey.Length == 0) throw new InvalidOperationException("Falta la clave de transmisión.");
        }
        if (s.ObsPort is < 1 or > 65535) throw new InvalidOperationException("El puerto de OBS no es válido.");
        if (s.BitrateKbps is < 100 or > 100_000) throw new InvalidOperationException("El bitrate debe estar entre 100 y 100000 kbps.");
        if (s.Fps is < 1 or > 120) throw new InvalidOperationException("Los FPS deben estar entre 1 y 120.");
        if (s.KeyframeSeconds is < 1 or > 10) throw new InvalidOperationException("El intervalo de keyframe debe estar entre 1 y 10 segundos.");
        if (s.AudioBitrateKbps is < 32 or > 320) throw new InvalidOperationException("El bitrate de audio debe estar entre 32 y 320 kbps.");
        if (s.AudioDevice.Length > 300 || s.AudioDevice.Any(char.IsControl))
            throw new InvalidOperationException("El dispositivo de audio contiene caracteres no válidos o es demasiado largo.");
        if (s.AudioDevice.StartsWith('-'))
            throw new InvalidOperationException("El dispositivo de audio no puede empezar con '-'.");
        if (s.MicrophoneDevice.Length > 300 || s.MicrophoneDevice.Any(char.IsControl))
            throw new InvalidOperationException("El dispositivo de micrófono contiene caracteres no válidos o es demasiado largo.");
        if (s.MicrophoneDevice.StartsWith('-'))
            throw new InvalidOperationException("El dispositivo de micrófono no puede empezar con '-'.");
        if (s.VideoFilter.Length > 500 || s.VideoFilter.Any(char.IsControl))
            throw new InvalidOperationException("El filtro de video contiene caracteres no válidos o es demasiado largo.");
        if (s.VideoFilter.StartsWith('-'))
            throw new InvalidOperationException("El filtro de video no puede empezar con '-'.");
        if (s.VideoFilter.Length > 0 &&
            (!SafeVideoFilterPattern.IsMatch(s.VideoFilter) || BlockedVideoFilterNamePattern.IsMatch(s.VideoFilter)))
            throw new InvalidOperationException("El filtro de video contiene sintaxis o filtros no permitidos.");
        if (!IsSafeRecordingDirectory(s.RecordingDirectory))
            throw new InvalidOperationException("La carpeta de grabación contiene caracteres no válidos o es demasiado larga.");
        return s;
    }

    private static string Pick(string? value, (string Alias, string Canonical)[] options, string fallback)
    {
        string key = value?.Trim().ToLowerInvariant() ?? "";
        foreach ((string alias, string canonical) in options)
            if (string.Equals(key, alias, StringComparison.Ordinal)) return canonical;
        return fallback;
    }

    private static string MapPreset(string encoder, string preset)
    {
        string value = preset.ToLowerInvariant();
        if (encoder == "h264_nvenc")
            return value switch
            {
                "ultrafast" or "superfast" or "veryfast" => "p1",
                "faster" or "fast" => "p2",
                "medium" => "p3",
                "slow" => "p4",
                "slower" or "veryslow" => "p5",
                _ => "p3"
            };
        if (encoder == "h264_qsv")
            return value is "ultrafast" or "superfast" or "veryfast" ? "veryfast" :
                value is "slow" or "slower" or "veryslow" ? "slow" : "medium";
        if (encoder == "h264_amf")
            return value is "ultrafast" or "superfast" or "veryfast" ? "speed" :
                value is "slow" or "slower" or "veryslow" ? "quality" : "balanced";
        return NLStreamSettings.Presets.Contains(value) ? value : "veryfast";
    }

    private void StartFfmpeg(NLStreamSettings s)
    {
        s = ResolveRuntimeVideoSource(s);
        string? executable = Environment.GetEnvironmentVariable("NOVORA_FFMPEG");
        if (string.IsNullOrWhiteSpace(executable)) executable = "ffmpeg";
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
        DisposeAudioFeeds(ref _liveRawAudioFeeds);
        RawVideoInputSpec? rawSpec = null;
        if (UsesFrameProvider(s))
        {
            RawVideoLoopbackFeed feed = CreateFrameProviderFeed(s);
            Interlocked.Exchange(ref _liveRawVideoFeed, feed)?.Dispose();
            rawSpec = new RawVideoInputSpec(feed.Width, feed.Height, feed.LocalFfmpegUrl);
        }

        List<RawAudioInputSpec?>? rawAudios = null;
        try
        {
            rawAudios = CreateAudioLoopbackFeeds(s, out List<RawAudioLoopbackFeed>? audioFeeds);
            if (audioFeeds is { Count: > 0 })
            {
                List<RawAudioLoopbackFeed>? previousFeeds = Interlocked.Exchange(ref _liveRawAudioFeeds, audioFeeds);
                DisposeAudioFeedList(previousFeeds);
            }
        }
        catch
        {
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            throw;
        }

        _lastFfmpegError = null;
        _lastProxyError = null;
        Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
        RtmpLoopbackProxy proxy;
        try
        {
            proxy = new(s.RtmpUrl, s.RtmpKey, err =>
            {
                _lastProxyError = err;
                Report("RTMP: " + err);
            });
        }
        catch
        {
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            throw;
        }
        Interlocked.Exchange(ref _rtmpProxy, proxy)?.Dispose();
        List<string> args;
        try
        {
            args = BuildFfmpegArgumentList(s, rawSpec, rawAudios);
        }
        catch
        {
            Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            throw;
        }
        args.RemoveAt(args.Count - 1);
        if (!string.IsNullOrWhiteSpace(proxy.RemoteTcUrl))
            args.AddRange(["-rtmp_tcurl", proxy.RemoteTcUrl]);
        if (!string.IsNullOrWhiteSpace(proxy.RemoteApp))
            args.AddRange(["-rtmp_app", proxy.RemoteApp]);
        args.Add(proxy.LocalFfmpegUrl);
        foreach (string argument in args) info.ArgumentList.Add(argument);

        Interlocked.Exchange(ref _ffmpeg, null)?.Dispose();
        Process currentProcess;
        try
        {
            currentProcess = Process.Start(info) ?? throw new InvalidOperationException("No se pudo iniciar ffmpeg.");
            _ffmpeg = currentProcess;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            throw new InvalidOperationException("ffmpeg no está instalado o no está en el PATH.");
        }
        catch
        {
            Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            throw;
        }

        string maskedUrl = MaskRtmpUrl(s.RtmpUrl);
        string rtmpKeyToRedact = s.RtmpKey;
        var stderrDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        currentProcess.EnableRaisingEvents = true;
        currentProcess.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                stderrDone.TrySetResult();
                return;
            }
            string sanitized = SanitizeFfmpegText(e.Data, proxy.LocalFfmpegUrl, maskedUrl, proxy.Placeholder, rtmpKeyToRedact);
            OnFfmpegLine(sanitized);
        };
        currentProcess.OutputDataReceived += (_, _) => { };
        currentProcess.BeginErrorReadLine();
        currentProcess.BeginOutputReadLine();
        _isLive = true;
        int exitHandled = 0;
        void HandleLiveExit()
        {
            if (!ReferenceEquals(_ffmpeg, currentProcess)) return;
            if (Interlocked.Exchange(ref exitHandled, 1) != 0) return;
            int code;
            try { code = currentProcess.ExitCode; }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { code = -1; }
            if (code != 0 && !_stoppingFfmpeg)
            {
                try { stderrDone.Task.Wait(250); } catch { }
            }
            string? proxyErr = proxy.LastError ?? _lastProxyError;
            string? ffmpegErr = _lastFfmpegError;
            string? remoteClosed = proxy.RemoteClosedNotice;
            Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            if (_stoppingFfmpeg) return;
            _isLive = false;
            string? cause = !string.IsNullOrWhiteSpace(proxyErr)
                ? proxyErr
                : !string.IsNullOrWhiteSpace(ffmpegErr) && !IsCascadingBrokenPipeLine(ffmpegErr)
                    ? ffmpegErr
                    : !string.IsNullOrWhiteSpace(remoteClosed)
                        ? remoteClosed
                        : ffmpegErr;
            string detail = code == 0
                ? "ffmpeg terminó la transmisión."
                : string.IsNullOrWhiteSpace(cause)
                    ? $"ffmpeg terminó con código {code}."
                    : $"ffmpeg terminó con código {code}: {Clip(cause)}";
            Report("RTMP: " + detail);
            // Código de salida real; no se presenta como una métrica de red.
            Publish(new NLStreamMonitorSample(
                DateTimeOffset.UtcNow, NLStreamMode.Rtmp,
                code == 0 ? NLStreamMonitorState.Idle : NLStreamMonitorState.Error,
                null, null, null, null, null, null,
                detail));
        }

        currentProcess.Exited += (_, _) => HandleLiveExit();
        if (currentProcess.HasExited && _isLive && ReferenceEquals(_ffmpeg, currentProcess))
        {
            HandleLiveExit();
            return;
        }
        Report($"RTMP: transmisión iniciada ({NLStreamSettings.DescribeVideoSource(s.VideoSource, s.VideoSourceInput, s.VideoSourceLabel)}).");
    }

    private void StartRecFfmpeg(NLStreamSettings s, string outputPath)
    {
        s = ResolveRuntimeVideoSource(s);
        string? executable = Environment.GetEnvironmentVariable("NOVORA_FFMPEG");
        if (string.IsNullOrWhiteSpace(executable)) executable = "ffmpeg";
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };

        Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
        DisposeAudioFeeds(ref _recRawAudioFeeds);
        RawVideoInputSpec? rawSpec = null;
        if (UsesFrameProvider(s))
        {
            RawVideoLoopbackFeed feed = CreateFrameProviderFeed(s);
            Interlocked.Exchange(ref _recRawVideoFeed, feed)?.Dispose();
            rawSpec = new RawVideoInputSpec(feed.Width, feed.Height, feed.LocalFfmpegUrl);
        }

        List<RawAudioInputSpec?>? rawAudios = null;
        try
        {
            rawAudios = CreateAudioLoopbackFeeds(s, out List<RawAudioLoopbackFeed>? audioFeeds);
            if (audioFeeds is { Count: > 0 })
            {
                List<RawAudioLoopbackFeed>? previousFeeds = Interlocked.Exchange(ref _recRawAudioFeeds, audioFeeds);
                DisposeAudioFeedList(previousFeeds);
            }
        }
        catch
        {
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            throw;
        }

        List<string> args;
        try
        {
            args = BuildFfmpegRecordingArgumentList(s, outputPath, rawSpec, rawAudios);
        }
        catch
        {
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            throw;
        }
        foreach (string argument in args) info.ArgumentList.Add(argument);

        Interlocked.Exchange(ref _recFfmpeg, null)?.Dispose();
        Process currentProcess;
        try
        {
            currentProcess = Process.Start(info) ?? throw new InvalidOperationException("No se pudo iniciar ffmpeg para grabar.");
            _recFfmpeg = currentProcess;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            throw new InvalidOperationException("ffmpeg no está instalado o no está en el PATH.");
        }
        catch
        {
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            throw;
        }

        _lastRecFfmpegError = null;
        var recStderrDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        currentProcess.EnableRaisingEvents = true;
        currentProcess.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                recStderrDone.TrySetResult();
                return;
            }
            string text = e.Data.Trim();
            if (text.Length > 0 && FfmpegFailure.IsMatch(text))
                _lastRecFfmpegError = text;
        };
        currentProcess.OutputDataReceived += (_, _) => { };
        currentProcess.BeginErrorReadLine();
        currentProcess.BeginOutputReadLine();
        _isRecording = true;
        int exitHandled = 0;
        void HandleRecExit()
        {
            if (!ReferenceEquals(_recFfmpeg, currentProcess)) return;
            if (Interlocked.Exchange(ref exitHandled, 1) != 0) return;
            int code;
            try { code = currentProcess.ExitCode; }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { code = -1; }
            if (code != 0 && !_stoppingRecFfmpeg)
            {
                try { recStderrDone.Task.Wait(250); } catch { }
            }
            Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _recRawAudioFeeds);
            if (_stoppingRecFfmpeg) return;
            _isRecording = false;
            string? recErr = _lastRecFfmpegError;
            Report(code == 0
                ? $"REC: grabación guardada en {Path.GetFileName(outputPath)}."
                : string.IsNullOrWhiteSpace(recErr)
                    ? $"REC: ffmpeg terminó con código {code}."
                    : $"REC: ffmpeg terminó con código {code}: {Clip(recErr)}");
            RecordingChanged?.Invoke(false, outputPath);
        }

        currentProcess.Exited += (_, _) => HandleRecExit();
        if (currentProcess.HasExited && _isRecording && ReferenceEquals(_recFfmpeg, currentProcess))
        {
            HandleRecExit();
            return;
        }
        Report($"REC: grabando {NLStreamSettings.DescribeVideoSource(s.VideoSource, s.VideoSourceInput, s.VideoSourceLabel)} → {Path.GetFileName(outputPath)}");
        RecordingChanged?.Invoke(true, outputPath);
    }

    private RawVideoLoopbackFeed CreateFrameProviderFeed(NLStreamSettings s)
    {
        NLStreamFrameProvider? provider = _visionFrameProvider;
        bool isVisionEngine = s.VideoSource == NLStreamVideoSource.VisionEngine;
        if (provider is null)
        {
            throw new InvalidOperationException(isVisionEngine
                ? "No hay proveedor de video de VisionEngine conectado."
                : "No hay proveedor de captura de pantalla/ventana activo (Portal Wayland). Selecciona y activa la captura de pantalla o ventana primero.");
        }

        long seq = 0;
        byte[]? initial = null;
        if (!provider(ref seq, ref initial, out int w, out int h, out _) || initial is null || w < 2 || h < 2)
        {
            throw new InvalidOperationException(isVisionEngine
                ? "No hay señal activa de VisionEngine. Inicia VER PANTALLA antes de usar VisionEngine como fuente de video."
                : "No hay señal activa del Portal Wayland. Selecciona y activa primero la pantalla o ventana a capturar.");
        }

        int evenW = Math.Max(2, w & ~1);
        int evenH = Math.Max(2, h & ~1);
        return new RawVideoLoopbackFeed(provider, evenW, evenH, s.Fps, initial, w, h);
    }

    private List<RawAudioInputSpec?>? CreateAudioLoopbackFeeds(
        NLStreamSettings s,
        out List<RawAudioLoopbackFeed>? activeFeeds)
    {
        activeFeeds = null;
        bool macAudioMuxed = OperatingSystem.IsMacOS() &&
            !UsesFrameProvider(s) &&
            s.VideoSource is NLStreamVideoSource.Desktop or NLStreamVideoSource.Camera;

        var slots = new List<(string DeviceId, bool IsMicrophone)>();
        if (s.AudioEnabled && !macAudioMuxed)
            slots.Add((s.AudioDevice, false));
        if (s.MicrophoneEnabled)
            slots.Add((s.MicrophoneDevice, true));

        if (slots.Count == 0)
            return null;

        NLStreamAudioSessionFactory? factory = _audioSessionFactory;
        var specs = new List<RawAudioInputSpec?>(slots.Count);
        var createdFeeds = new List<RawAudioLoopbackFeed>();

        try
        {
            foreach ((string deviceId, bool isMic) in slots)
            {
                INLStreamAudioSession? session = factory?.Invoke(s, deviceId, isMic);
                if (session is null)
                {
                    if (OperatingSystem.IsWindows() && IsManagedWindowsAudioDevice(deviceId, isMic))
                    {
                        throw new InvalidOperationException(
                            "No hay proveedor de captura de audio Windows conectado para esta fuente.");
                    }
                    specs.Add(null);
                    continue;
                }

                var feed = new RawAudioLoopbackFeed(session, sampleRate: 48000, channels: 2);
                createdFeeds.Add(feed);
                specs.Add(new RawAudioInputSpec(feed.SampleRate, feed.Channels, feed.LocalFfmpegUrl));
            }
        }
        catch
        {
            DisposeAudioFeedList(createdFeeds);
            throw;
        }

        if (createdFeeds.Count > 0)
            activeFeeds = createdFeeds;
        return specs;
    }

    private static void DisposeAudioFeeds(ref List<RawAudioLoopbackFeed>? slot)
    {
        List<RawAudioLoopbackFeed>? list = Interlocked.Exchange(ref slot, null);
        DisposeAudioFeedList(list);
    }

    private static void DisposeAudioFeedList(List<RawAudioLoopbackFeed>? list)
    {
        if (list is null) return;
        foreach (RawAudioLoopbackFeed feed in list)
        {
            try { feed.Dispose(); } catch { }
        }
    }

    private async Task StopFfmpegAsync()
    {
        Process? process = Interlocked.Exchange(ref _ffmpeg, null);
        _stoppingFfmpeg = true;
        try
        {
            if (process is null) return;
            try
            {
                if (!process.HasExited)
                {
                    await process.StandardInput.WriteLineAsync("q").ConfigureAwait(false);
                    await process.StandardInput.FlushAsync().ConfigureAwait(false);
                    if (!process.WaitForExit(5000)) process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
            {
                // El proceso ya terminó o la tubería se cerró entre la comprobación y la escritura.
            }
            finally
            {
                process.Dispose();
            }
            Report("RTMP: transmisión detenida.");
        }
        finally
        {
            Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
            Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
            DisposeAudioFeeds(ref _liveRawAudioFeeds);
            _stoppingFfmpeg = false;
            _isLive = false;
        }
    }

    private void OnFfmpegLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || _monitorMode != NLStreamMode.Rtmp) return;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string text = line.Trim();

        // Los errores de ffmpeg son una respuesta real del transporte: se muestran
        // tal cual, sin rellenar métricas que el proceso no entregó.
        if (FfmpegFailure.IsMatch(text))
        {
            // Conservar el primer error específico (p. ej. Server error / rechazo RTMP / fallo de audio)
            // sin dejar que el cierre en cascada ("Broken pipe", "Error closing file", "Conversion failed!") lo sobrescriba.
            if (string.IsNullOrWhiteSpace(_lastFfmpegError) ||
                (IsSecondaryFfmpegError(_lastFfmpegError) && !IsSecondaryFfmpegError(text)))
                _lastFfmpegError = text;
            _lastSignalUtc = now;
            Report("RTMP: " + text);
            Publish(new NLStreamMonitorSample(
                now, NLStreamMode.Rtmp, NLStreamMonitorState.Error,
                null, null, null, null, null, null, Clip(_lastFfmpegError ?? text)));
            return;
        }

        Match match = FfmpegProgress.Match(text);
        if (!match.Success) return;

        double? fps = ParseOptional(match.Groups["fps"].Value);
        double? bitrate = ParseOptional(match.Groups["bitrate"].Value);
        double? speed = ParseOptional(match.Groups["speed"].Value);
        double? quality = ParseOptional(match.Groups["q"].Value);
        TimeSpan? duration = ParseOptionalTimestamp(match.Groups["time"].Value);

        _lastSignalUtc = now;
        Publish(new NLStreamMonitorSample(
            now, NLStreamMode.Rtmp,
            _isLive ? NLStreamMonitorState.Active : NLStreamMonitorState.Idle,
            fps, bitrate, duration, speed, null, null,
            $"Muestra real de ffmpeg · q={quality?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"}"));
    }

    private static bool IsSecondaryFfmpegError(string text) =>
        text.Equals("Conversion failed!", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Error opening output files:", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Error opening input files:", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Error opening output file ", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Error opening input file ", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Error muxing a packet", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Task finished with error code:", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Terminating thread with return code", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Error writing trailer:", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Error closing file:", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("Failed to update header with correct", StringComparison.OrdinalIgnoreCase) ||
        IsCascadingBrokenPipeLine(text);

    private static bool IsCascadingBrokenPipeLine(string text) =>
        text.Contains("Broken pipe", StringComparison.OrdinalIgnoreCase) &&
        (text.Contains("Error submitting a packet to the muxer", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("Task finished with error code", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("Terminating thread with return code", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("Error writing trailer", StringComparison.OrdinalIgnoreCase) ||
         text.Contains("Error closing file", StringComparison.OrdinalIgnoreCase));

    private static string Clip(string value) => value.Length <= 180 ? value : value[..180] + "…";

    private static string SanitizeFfmpegText(
        string line,
        string localUrl,
        string maskedUrl,
        string placeholder,
        string rtmpKey)
    {
        string result = line;
        if (!string.IsNullOrEmpty(localUrl))
            result = result.Replace(localUrl, maskedUrl, StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(placeholder))
            result = result.Replace(placeholder, "***", StringComparison.Ordinal);
        if (!string.IsNullOrEmpty(rtmpKey))
            result = result.Replace(rtmpKey, "***", StringComparison.Ordinal);
        return result;
    }

    private async Task ObsConnectAsync(NLStreamSettings s, CancellationToken ct)
    {
        await _obsGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _obs?.Dispose();
            _obs = new ClientWebSocket();
            _obs.Options.AddSubProtocol("obswebsocket.json");
            await _obs.ConnectAsync(BuildObsWebSocketUri(s.ObsHost, s.ObsPort), ct).ConfigureAwait(false);

            JsonObject hello = await ReceiveAsync(ct).ConfigureAwait(false);
            JsonObject helloData = (hello["d"] as JsonObject) ?? new JsonObject();
            var identify = new JsonObject { ["rpcVersion"] = 1 };
            if (helloData["authentication"] is JsonObject auth &&
                TryString(auth, "salt", out string? salt) && TryString(auth, "challenge", out string? challenge))
            {
                // OBS WebSocket v5: base64(sha256(base64(sha256(password + salt)) + challenge))
                string secret = Convert.ToBase64String(
                    SHA256.HashData(Encoding.UTF8.GetBytes(s.ObsPassword + salt)));
                identify["authentication"] = Convert.ToBase64String(
                    SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
            }
            await SendAsync(new JsonObject { ["op"] = 1, ["d"] = identify }, ct).ConfigureAwait(false);

            JsonObject identified = await ReceiveAsync(ct).ConfigureAwait(false);
            if (identified["op"]?.GetValue<int>() != 2)
                throw new InvalidOperationException("OBS rechazó la conexión. Revisa la contraseña de WebSocket.");
            Report("OBS: conectado.");
        }
        finally
        {
            _obsGate.Release();
        }
    }

    private async Task<JsonObject> ObsRequestAsync(
        string requestType, CancellationToken ct, JsonObject? requestData = null)
    {
        await _obsGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await ObsRequestCoreAsync(requestType, ct, requestData).ConfigureAwait(false);
        }
        finally
        {
            _obsGate.Release();
        }
    }

    private async Task<JsonObject> ObsRequestCoreAsync(
        string requestType, CancellationToken ct, JsonObject? requestData)
    {
        if (_obs is null || _obs.State != WebSocketState.Open)
            throw new InvalidOperationException("OBS no está conectado.");
        string requestId = Guid.NewGuid().ToString("N");
        var payload = new JsonObject
        {
            ["op"] = 6,
            ["d"] = new JsonObject
            {
                ["requestType"] = requestType,
                ["requestId"] = requestId
            }
        };
        if (requestData is not null) payload["d"]!["requestData"] = requestData;
        await SendAsync(payload, ct).ConfigureAwait(false);

        while (true)
        {
            JsonObject message = await ReceiveAsync(ct).ConfigureAwait(false);
            // Op 7 = RequestResponse. Los eventos (op 5) se ignoran; el monitor usa polling.
            if (message["op"]?.GetValue<int>() == 7 &&
                message["d"]?["requestId"]?.GetValue<string>() == requestId)
                return (JsonObject)message["d"]!;
        }
    }

    private async Task<NLStreamMonitorSample?> ReadObsStatusAsync(CancellationToken ct)
    {
        if (_obs is null || _obs.State != WebSocketState.Open) return null;
        try
        {
            // Campos verificado en obs-websocket v5: GetStreamStatus y GetStats.
            JsonObject response = await ObsRequestAsync("GetStreamStatus", ct).ConfigureAwait(false);
            if (!IsOk(response)) return null;
            JsonObject data = response["responseData"] as JsonObject ?? new JsonObject();

            bool active = TryBool(data, "outputActive", out bool parsedActive) && parsedActive;
            bool reconnecting = TryBool(data, "outputReconnecting", out bool parsedReconnecting) && parsedReconnecting;
            long? skipped = TryLong(data, "outputSkippedFrames", out long parsedSkipped) ? parsedSkipped : null;
            long? bytes = TryLong(data, "outputBytes", out long parsedBytes) ? parsedBytes : null;
            double? congestion = TryDouble(data, "outputCongestion", out double parsedCongestion) ? parsedCongestion : null;
            TimeSpan? duration = TryDouble(data, "outputDuration", out double parsedDuration)
                ? TimeSpan.FromMilliseconds(Math.Max(0, parsedDuration))
                : null;
            TryString(data, "outputTimecode", out string? timecode);

            DateTimeOffset now = DateTimeOffset.UtcNow;
            _lastSignalUtc = now; // la respuesta de OBS es una señal real.

            // OBS no entrega bits/s. El bitrate se mide del delta de bytes enviados;
            // si el contador se reinicia no se inventa un valor.
            if (bytes is { } total)
            {
                if (_obsLastBytes is { } previous && _obsLastBytesAt is { } previousAt && total >= previous)
                {
                    double seconds = (now - previousAt).TotalSeconds;
                    if (seconds >= 0.25)
                        _obsBitrateKbps = (total - previous) * 8.0 / seconds / 1000.0;
                }
                else
                {
                    _obsBitrateKbps = null;
                }
                if (_obsLastBytes != total || _obsLastBytesAt is null)
                {
                    _obsLastBytes = total;
                    _obsLastBytesAt = now;
                }
            }

            // activeFps es FPS de render de OBS, no FPS de red. Se identifica como tal.
            double? fps = null;
            try
            {
                JsonObject stats = await ObsRequestAsync("GetStats", ct).ConfigureAwait(false);
                if (IsOk(stats) && stats["responseData"] is JsonObject statsData &&
                    TryDouble(statsData, "activeFps", out double parsedFps))
                    fps = parsedFps;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // OBS no reportó FPS: el campo queda en "—", nunca en 0.
            }

            if (!active && _isLive)
            {
                _isLive = false;
                Report("OBS: la transmisión se detuvo desde OBS.");
            }

            NLStreamMonitorState state = !active
                ? NLStreamMonitorState.Idle
                : reconnecting
                    ? NLStreamMonitorState.Reconnecting
                    : NLStreamMonitorState.Active;

            return new NLStreamMonitorSample(
                now, NLStreamMode.ObsWebSocket, state, fps, _obsBitrateKbps, duration,
                null, congestion, skipped,
                $"OBS · timecode {timecode ?? "--:--:--"} · frames omitidos {skipped?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—"} · bitrate medido de bytes enviados · FPS de render OBS");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void StartMonitor(NLStreamMode mode)
    {
        _monitorCts?.Cancel();
        _monitorCts = new CancellationTokenSource();
        CancellationToken token = _monitorCts.Token;
        _monitorMode = mode;
        _monitorTask = Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (mode == NLStreamMode.ObsWebSocket)
                    {
                        NLStreamMonitorSample? sample = await ReadObsStatusAsync(token).ConfigureAwait(false);
                        if (sample is not null) Publish(sample);
                    }
                    else if (_isLive && IsFfmpegSignalStale && _lastSample?.State != NLStreamMonitorState.Error)
                    {
                        // ffmpeg abierto sin progreso no es "en vivo confirmado".
                        if (_lastSample?.State != NLStreamMonitorState.NoSignal)
                            Publish(NoSignalSample("ffmpeg sigue abierto, pero no reporta progreso."));
                    }
                    await Task.Delay(1000, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Monitor detenido a propósito.
            }
            catch (Exception ex)
            {
                Report("Monitor de streaming: " + ex.Message);
            }
        }, token);
    }

    private async Task StopMonitorAsync()
    {
        _monitorCts?.Cancel();
        Task? task = _monitorTask;
        if (task is not null)
        {
            try { await task.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (Exception) { }
        }
        _monitorCts?.Dispose();
        _monitorCts = null;
        _monitorTask = null;
    }

    private static NLStreamMonitorSample NoSignalSample(string detail) => new(
        DateTimeOffset.UtcNow, NLStreamMode.Rtmp, NLStreamMonitorState.NoSignal,
        null, null, null, null, null, null, detail);

    private static NLStreamMonitorSample IdleSample(NLStreamMode mode, string? detail = null) => new(
        DateTimeOffset.UtcNow, mode, NLStreamMonitorState.Idle,
        null, null, null, null, null, null,
        detail ?? "Sin datos. Inicia la transmisión para ver respuestas reales del codificador.");

    private void Publish(NLStreamMonitorSample sample)
    {
        _lastSample = sample;
        MonitorChanged?.Invoke(sample);
    }

    private static void EnsureOk(JsonObject response, string failure)
    {
        if (IsOk(response)) return;
        string? comment = response["requestStatus"]?["comment"]?.GetValue<string>();
        throw new InvalidOperationException(comment is null ? failure : $"{failure}: {comment}");
    }

    private static bool IsOk(JsonObject response) =>
        response["requestStatus"]?["result"]?.GetValue<bool>() ?? false;

    private async Task SendAsync(JsonObject payload, CancellationToken ct)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(payload.ToJsonString());
        await _obs!.SendAsync(bytes, WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
    }

    private async Task<JsonObject> ReceiveAsync(CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            WebSocketReceiveResult result = await _obs!.ReceiveAsync(chunk, ct).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
                throw new InvalidOperationException("OBS cerró la conexión.");
            buffer.Write(chunk, 0, result.Count);
            if (result.EndOfMessage) break;
        }
        return JsonNode.Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)) as JsonObject
            ?? throw new InvalidDataException("OBS envió una respuesta no válida.");
    }

    private static bool TryBool(JsonObject o, string key, out bool value)
    {
        value = false;
        try { if (o[key] is JsonNode node) { value = node.GetValue<bool>(); return true; } }
        catch (InvalidOperationException) { }
        return false;
    }

    private static bool TryDouble(JsonObject o, string key, out double value)
    {
        value = 0;
        try { if (o[key] is JsonNode node) { value = node.GetValue<double>(); return true; } }
        catch (InvalidOperationException) { }
        return false;
    }

    private static bool TryLong(JsonObject o, string key, out long value)
    {
        value = 0;
        try { if (o[key] is JsonNode node) { value = node.GetValue<long>(); return true; } }
        catch (InvalidOperationException) { }
        return false;
    }

    private static bool TryString(JsonObject o, string key, out string? value)
    {
        value = null;
        try { if (o[key] is JsonNode node) { value = node.GetValue<string>(); return true; } }
        catch (InvalidOperationException) { }
        return false;
    }

    /// <summary>Vector vacío cuando la fuente no entregó el dato; nunca un cero falso.</summary>
    private static double? ParseOptional(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
            ? result
            : null;

    private static TimeSpan? ParseOptionalTimestamp(string value)
    {
        if (TimeSpan.TryParseExact(value, @"hh\:mm\:ss\.FFFFFFF", CultureInfo.InvariantCulture, out TimeSpan result) ||
            TimeSpan.TryParseExact(value, @"hh\:mm\:ss", CultureInfo.InvariantCulture, out result))
            return result;
        return null;
    }

    private static string Fmt(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Fmt(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string QuoteForDisplay(string value)
    {
        if (value.Length > 0 && value.All(c =>
                char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '/' or ':' or '=' or '@' or '?' or '&'))
            return value;
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private void Report(string message) => StatusChanged?.Invoke(message);

    public async ValueTask DisposeAsync()
    {
        await StopMonitorAsync().ConfigureAwait(false);
        _isLive = false;
        _isRecording = false;
        Process? ffmpeg = Interlocked.Exchange(ref _ffmpeg, null);
        if (ffmpeg is not null)
        {
            try
            {
                if (!ffmpeg.HasExited) ffmpeg.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            ffmpeg.Dispose();
        }
        Interlocked.Exchange(ref _rtmpProxy, null)?.Dispose();
        Interlocked.Exchange(ref _liveRawVideoFeed, null)?.Dispose();
        DisposeAudioFeeds(ref _liveRawAudioFeeds);

        Process? recFfmpeg = Interlocked.Exchange(ref _recFfmpeg, null);
        if (recFfmpeg is not null)
        {
            try
            {
                if (!recFfmpeg.HasExited) recFfmpeg.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            recFfmpeg.Dispose();
        }
        Interlocked.Exchange(ref _recRawVideoFeed, null)?.Dispose();
        DisposeAudioFeeds(ref _recRawAudioFeeds);

        if (_obs is not null)
        {
            try
            {
                if (_obs.State == WebSocketState.Open)
                    await _obs.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None).ConfigureAwait(false);
            }
            catch (WebSocketException) { }
            _obs.Dispose();
        }
        _obsGate.Dispose();
    }

    /// <summary>
    /// Servidor TCP loopback (127.0.0.1) que entrega frames RGBA de VisionEngine a ffmpeg
    /// en tiempo real con pacing constante y ajuste automático si cambia la orientación.
    /// </summary>
    private sealed class RawVideoLoopbackFeed : IDisposable
    {
        private readonly NLStreamFrameProvider _provider;
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly int _fps;
        private byte[] _frameBuffer;
        private int _disposed;

        public int Width { get; }
        public int Height { get; }
        public string LocalFfmpegUrl { get; }

        public RawVideoLoopbackFeed(
            NLStreamFrameProvider provider,
            int targetWidth,
            int targetHeight,
            int fps,
            byte[] initialFrame,
            int initialWidth,
            int initialHeight)
        {
            _provider = provider;
            Width = targetWidth;
            Height = targetHeight;
            _fps = Math.Clamp(fps, 1, 120);
            _frameBuffer = new byte[checked(Width * Height * 4)];
            BlitToTarget(initialFrame, initialWidth, initialHeight, _frameBuffer, Width, Height);

            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start(1);
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            LocalFfmpegUrl = $"tcp://127.0.0.1:{port}";
            _ = Task.Run(() => ServeAsync(_cts.Token));
        }

        private async Task ServeAsync(CancellationToken ct)
        {
            try
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                client.NoDelay = true;
                _listener.Stop();

                using NetworkStream stream = client.GetStream();
                long seq = 0;
                byte[]? scratch = null;
                double framePeriodMs = 1000.0 / _fps;
                var clock = Stopwatch.StartNew();
                long frameIndex = 0;

                while (!ct.IsCancellationRequested)
                {
                    if (_provider(ref seq, ref scratch, out int srcW, out int srcH, out bool updated) &&
                        updated && scratch is not null && srcW > 0 && srcH > 0)
                    {
                        BlitToTarget(scratch, srcW, srcH, _frameBuffer, Width, Height);
                    }

                    await stream.WriteAsync(_frameBuffer, ct).ConfigureAwait(false);
                    frameIndex++;
                    double nextMs = frameIndex * framePeriodMs;
                    double elapsedMs = clock.Elapsed.TotalMilliseconds;
                    if (elapsedMs - nextMs > framePeriodMs * 2)
                    {
                        // Si ffmpeg se pausó durante el handshake RTMP o un pico de carga, reanclar el reloj
                        // en lugar de enviar una ráfaga de frames sin pausa al destrabarse.
                        clock.Restart();
                        frameIndex = 0;
                        continue;
                    }
                    int waitMs = (int)Math.Round(nextMs - elapsedMs);
                    if (waitMs > 1)
                        await Task.Delay(waitMs, ct).ConfigureAwait(false);
                }
            }
            catch
            {
            }
        }

        private static void BlitToTarget(byte[] src, int srcW, int srcH, byte[] dst, int dstW, int dstH)
        {
            int srcRowBytes = srcW * 4;
            int dstRowBytes = dstW * 4;
            if (srcW == dstW && srcH == dstH && src.Length >= dst.Length)
            {
                Buffer.BlockCopy(src, 0, dst, 0, dst.Length);
                return;
            }

            Array.Clear(dst);
            double scale = Math.Min((double)dstW / srcW, (double)dstH / srcH);
            int fitW = Math.Max(1, Math.Min(dstW, (int)Math.Round(srcW * scale)));
            int fitH = Math.Max(1, Math.Min(dstH, (int)Math.Round(srcH * scale)));
            int offX = (dstW - fitW) / 2;
            int offY = (dstH - fitH) / 2;

            for (int y = 0; y < fitH; y++)
            {
                int sy = Math.Min(srcH - 1, (int)(y * (double)srcH / fitH));
                int srcYOff = sy * srcRowBytes;
                int dstYOff = (offY + y) * dstRowBytes;
                for (int x = 0; x < fitW; x++)
                {
                    int sx = Math.Min(srcW - 1, (int)(x * (double)srcW / fitW));
                    int sIdx = srcYOff + sx * 4;
                    int dIdx = dstYOff + (offX + x) * 4;
                    if (sIdx + 3 < src.Length && dIdx + 3 < dst.Length)
                    {
                        dst[dIdx] = src[sIdx];
                        dst[dIdx + 1] = src[sIdx + 1];
                        dst[dIdx + 2] = src[sIdx + 2];
                        dst[dIdx + 3] = src[sIdx + 3];
                    }
                }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            try { _listener.Stop(); } catch { }
            _cts.Dispose();
        }
    }

    /// <summary>
    /// Servidor TCP loopback (127.0.0.1) que entrega PCM16LE estéreo (48 kHz) en vivo a ffmpeg
    /// con pacing constante de 20 ms y relleno automático de silencio para evitar bloqueos o
    /// cortes RTMP cuando el sistema o el teléfono están en silencio.
    /// </summary>
    internal sealed class RawAudioLoopbackFeed : IDisposable
    {
        private const int ChunkDurationMs = 20;
        private const int MaxBufferedChunks = 10; // 200 ms máximo para mantener latencia acotada

        private readonly INLStreamAudioSession _session;
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly object _ringGate = new();
        private readonly byte[] _ring;
        private readonly int _chunkBytes;
        private readonly int _frameBytes;
        private int _ringHead;
        private int _ringCount;
        private int _disposed;

        public int SampleRate { get; }
        public int Channels { get; }
        public string LocalFfmpegUrl { get; }

        public RawAudioLoopbackFeed(INLStreamAudioSession session, int sampleRate = 48000, int channels = 2)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            SampleRate = sampleRate;
            Channels = channels;
            _frameBytes = checked(channels * 2);
            _chunkBytes = checked((sampleRate * ChunkDurationMs / 1000) * _frameBytes);
            _ring = new byte[checked(_chunkBytes * MaxBufferedChunks)];

            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start(1);
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            LocalFfmpegUrl = $"tcp://127.0.0.1:{port}";
            _ = Task.Run(() => ServeAsync(_cts.Token));
        }

        private void EnqueuePcm(ReadOnlySpan<byte> pcm)
        {
            if (pcm.IsEmpty || Volatile.Read(ref _disposed) != 0) return;
            int aligned = (pcm.Length / _frameBytes) * _frameBytes;
            if (aligned <= 0) return;

            ReadOnlySpan<byte> data = pcm[..aligned];
            if (data.Length > _ring.Length)
                data = data[^_ring.Length..];

            lock (_ringGate)
            {
                int overflow = (_ringCount + data.Length) - _ring.Length;
                if (overflow > 0)
                {
                    int drop = ((overflow + _frameBytes - 1) / _frameBytes) * _frameBytes;
                    if (drop >= _ringCount)
                    {
                        _ringHead = 0;
                        _ringCount = 0;
                    }
                    else
                    {
                        _ringHead = (_ringHead + drop) % _ring.Length;
                        _ringCount -= drop;
                    }
                }

                int writePos = (_ringHead + _ringCount) % _ring.Length;
                int first = Math.Min(data.Length, _ring.Length - writePos);
                data[..first].CopyTo(_ring.AsSpan(writePos, first));
                int remaining = data.Length - first;
                if (remaining > 0)
                    data.Slice(first, remaining).CopyTo(_ring.AsSpan(0, remaining));
                _ringCount += data.Length;
            }
        }

        private void DequeueChunk(byte[] destination)
        {
            int copied = 0;
            lock (_ringGate)
            {
                int available = Math.Min(_ringCount, destination.Length);
                if (available > 0)
                {
                    int first = Math.Min(available, _ring.Length - _ringHead);
                    Buffer.BlockCopy(_ring, _ringHead, destination, 0, first);
                    int remaining = available - first;
                    if (remaining > 0)
                        Buffer.BlockCopy(_ring, 0, destination, first, remaining);
                    _ringHead = (_ringHead + available) % _ring.Length;
                    _ringCount -= available;
                    copied = available;
                }
            }
            if (copied < destination.Length)
                Array.Clear(destination, copied, destination.Length - copied);
        }

        private async Task ServeAsync(CancellationToken ct)
        {
            try
            {
                using TcpClient client = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                client.NoDelay = true;
                _listener.Stop();

                _session.Start(EnqueuePcm);

                using NetworkStream stream = client.GetStream();
                byte[] outChunk = new byte[_chunkBytes];
                var clock = Stopwatch.StartNew();
                long chunkIndex = 0;

                while (!ct.IsCancellationRequested)
                {
                    DequeueChunk(outChunk);
                    await stream.WriteAsync(outChunk, ct).ConfigureAwait(false);
                    chunkIndex++;

                    double nextMs = chunkIndex * (double)ChunkDurationMs;
                    double elapsedMs = clock.Elapsed.TotalMilliseconds;
                    if (elapsedMs - nextMs > ChunkDurationMs * 10)
                    {
                        clock.Restart();
                        chunkIndex = 0;
                        continue;
                    }

                    int waitMs = (int)Math.Round(nextMs - elapsedMs);
                    if (waitMs > 1)
                        await Task.Delay(waitMs, ct).ConfigureAwait(false);
                }
            }
            catch
            {
            }
            finally
            {
                try { _session.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            try { _listener.Stop(); } catch { }
            try { _session.Dispose(); } catch { }
            _cts.Dispose();
        }
    }

    /// <summary>
    /// Proxy local 127.0.0.1 que evita exponer RtmpKey en la línea de comandos (argv) de ffmpeg.
    /// Sustituye un marcador efímero de idéntica longitud UTF-8 en todos los comandos AMF posteriores
    /// al handshake RTMP (releaseStream, FCPublish y publish), respetando cabeceras de continuación
    /// RTMP (0xC2..0xFF) en claves largas (> 99 bytes), y reenvía hacia rtmp:// o rtmps://.
    /// </summary>
    internal sealed class RtmpLoopbackProxy : IDisposable
    {
        private const int RtmpClientHandshakeBytes = 3073; // C0 (1) + C1 (1536) + C2 (1536)
        private const int PendingFlushIdleMs = 100;
        private static readonly TimeSpan UpstreamConnectTimeout = TimeSpan.FromSeconds(15);

        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly string _remoteHost;
        private readonly int _remotePort;
        private readonly bool _useTls;
        private readonly byte[] _placeholderBytes;
        private readonly byte[] _secretBytes;
        private readonly Action<string>? _onError;
        private int _disposed;

        public string LocalFfmpegUrl { get; }
        public string RemoteTcUrl { get; }
        public string RemoteApp { get; }
        public string Placeholder { get; }
        public string? LastError { get; private set; }
        public string? RemoteClosedNotice { get; private set; }

        public RtmpLoopbackProxy(string rtmpUrl, string rtmpKey, Action<string>? onError = null)
        {
            if (!Uri.TryCreate(rtmpUrl, UriKind.Absolute, out Uri? remote) ||
                (!remote.Scheme.Equals("rtmp", StringComparison.OrdinalIgnoreCase) &&
                 !remote.Scheme.Equals("rtmps", StringComparison.OrdinalIgnoreCase)) ||
                string.IsNullOrWhiteSpace(remote.Host))
                throw new InvalidOperationException("La URL RTMP debe usar rtmp:// o rtmps:// con un host válido.");

            _onError = onError;
            _useTls = remote.Scheme.Equals("rtmps", StringComparison.OrdinalIgnoreCase);
            _remoteHost = remote.DnsSafeHost;
            _remotePort = remote.IsDefaultPort ? (_useTls ? 443 : 1935) : remote.Port;
            string normalizedKey = rtmpKey.TrimStart('/');
            _secretBytes = Encoding.UTF8.GetBytes(normalizedKey);
            Placeholder = BuildSameLengthToken(_secretBytes.Length);
            _placeholderBytes = Encoding.UTF8.GetBytes(Placeholder);

            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start(1);
            int localPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            string appPath = remote.AbsolutePath.TrimEnd('/');
            if (string.IsNullOrEmpty(appPath)) appPath = "/live";
            string query = remote.Query;
            if (!string.IsNullOrEmpty(query) && normalizedKey.Contains('?', StringComparison.Ordinal))
                query = "&" + query.TrimStart('?');

            // tcUrl y app reales sin UserInfo ni RtmpKey para evitar rechazos de servidores que validan tcUrl.
            RemoteTcUrl = $"{remote.Scheme}://{remote.Authority}{appPath}{remote.Query}";
            RemoteApp = string.IsNullOrEmpty(remote.Query) ? appPath.TrimStart('/') : "";
            LocalFfmpegUrl = $"rtmp://127.0.0.1:{localPort}{appPath}/{Placeholder}{query}";
            _ = Task.Run(() => AcceptAndRelayAsync(_cts.Token));
        }

        private static string BuildSameLengthToken(int byteLength)
        {
            const string digits = "0123456789";
            const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            if (byteLength <= 0) return string.Empty;
            Span<byte> random = byteLength <= 256 ? stackalloc byte[byteLength] : new byte[byteLength];
            RandomNumberGenerator.Fill(random);
            var chars = new char[byteLength];
            // El primer carácter es siempre un dígito para no coincidir jamás con el final de AMF0 ("live", 0x05, 0x09).
            chars[0] = digits[random[0] % digits.Length];
            for (int i = 1; i < byteLength; i++)
                chars[i] = alphabet[random[i] % alphabet.Length];
            return new string(chars);
        }

        private async Task AcceptAndRelayAsync(CancellationToken ct)
        {
            TcpClient? local = null;
            try
            {
                local = await _listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                local.NoDelay = true;
                _listener.Stop();

                using var upstreamTcp = new TcpClient { NoDelay = true };
                using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectCts.CancelAfter(UpstreamConnectTimeout);
                    await upstreamTcp.ConnectAsync(_remoteHost, _remotePort, connectCts.Token).ConfigureAwait(false);
                }

                Stream upstream = upstreamTcp.GetStream();
                if (_useTls)
                {
                    var ssl = new SslStream(upstream, leaveInnerStreamOpen: false);
                    var sslOptions = new SslClientAuthenticationOptions
                    {
                        TargetHost = _remoteHost,
                        // En Linux/OpenSSL la comprobación CRL online falla si el servidor no adjunta OCSP o no hay CRL local.
                        CertificateRevocationCheckMode = OperatingSystem.IsWindows()
                            ? X509RevocationMode.Online
                            : X509RevocationMode.NoCheck
                    };
                    await ssl.AuthenticateAsClientAsync(sslOptions, ct).ConfigureAwait(false);
                    upstream = ssl;
                }

                await using (upstream)
                {
                    NetworkStream clientStream = local.GetStream();
                    using var relayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    Task outbound = PumpOutboundWithReplacementAsync(clientStream, upstream, relayCts.Token);
                    Task inbound = upstream.CopyToAsync(clientStream, relayCts.Token);
                    Task finished = await Task.WhenAny(outbound, inbound).ConfigureAwait(false);
                    if (ReferenceEquals(finished, outbound))
                    {
                        // Si el saliente falló/cerró primero, dar un breve margen para entregar _error/onStatus del servidor a ffmpeg.
                        await Task.WhenAny(inbound, Task.Delay(150, CancellationToken.None)).ConfigureAwait(false);
                    }
                    else
                    {
                        if (Volatile.Read(ref _disposed) == 0 && !ct.IsCancellationRequested && !inbound.IsFaulted)
                        {
                            RemoteClosedNotice =
                                $"El servidor RTMP ({_remoteHost}:{_remotePort}) cerró la conexión (Broken pipe). Revisa la clave de transmisión, el audio o la estabilidad de red.";
                        }
                        try
                        {
                            await clientStream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                            local.Client.Shutdown(SocketShutdown.Send);
                        }
                        catch { }
                        await Task.WhenAny(outbound, Task.Delay(150, CancellationToken.None)).ConfigureAwait(false);
                    }
                    relayCts.Cancel();
                    if (finished.IsFaulted)
                        await finished.ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested || Volatile.Read(ref _disposed) != 0)
            {
            }
            catch (Exception ex)
            {
                if (Volatile.Read(ref _disposed) == 0 && !ct.IsCancellationRequested)
                {
                    string message = DescribeProxyException(ex, _remoteHost, _remotePort, _useTls);
                    LastError = message;
                    _onError?.Invoke(message);
                }
            }
            finally
            {
                local?.Dispose();
            }
        }

        private static string DescribeProxyException(Exception ex, string host, int port, bool useTls)
        {
            if (ex is OperationCanceledException)
                return $"Tiempo de espera agotado al conectar con {host}:{port}.";
            if (ex is System.Security.Authentication.AuthenticationException)
                return $"Error TLS al conectar con {host}:{port}: {ex.Message}";
            if (ex is SocketException sock)
                return $"No se pudo conectar con {host}:{port} ({sock.SocketErrorCode}): {sock.Message}";
            if (useTls && ex.InnerException is System.Security.Authentication.AuthenticationException innerAuth)
                return $"Error TLS al conectar con {host}:{port}: {innerAuth.Message}";
            return $"Error de conexión RTMP hacia {host}:{port}: {ex.Message}";
        }

        private async Task PumpOutboundWithReplacementAsync(Stream source, Stream destination, CancellationToken ct)
        {
            if (_placeholderBytes.Length == 0)
            {
                await source.CopyToAsync(destination, ct).ConfigureAwait(false);
                return;
            }

            // RTMP envía C0+C1 (1537 B), espera S0+S1+S2 del servidor y luego envía C2 (1536 B).
            // Esos primeros 3073 bytes se reenvían inmediatamente sin retener keepTail para evitar deadlock.
            // Después del handshake se sustituyen TODAS las apariciones del marcador durante los primeros 64 KiB
            // (releaseStream, FCPublish y publish llegan en paquetes TCP separados tras _result de createStream).
            const int postHandshakeLimit = 65536;
            byte[] readBuf = new byte[8192];
            long handshakeRemaining = RtmpClientHandshakeBytes;
            var pending = new List<byte>(Math.Max(4096, _placeholderBytes.Length * 2));
            long processed = 0;

            while (handshakeRemaining > 0)
            {
                int read = await source.ReadAsync(readBuf, ct).ConfigureAwait(false);
                if (read <= 0) return;

                int passthrough = (int)Math.Min(read, handshakeRemaining);
                await destination.WriteAsync(readBuf.AsMemory(0, passthrough), ct).ConfigureAwait(false);
                await destination.FlushAsync(ct).ConfigureAwait(false);
                handshakeRemaining -= passthrough;

                if (read > passthrough)
                {
                    for (int i = passthrough; i < read; i++) pending.Add(readBuf[i]);
                    processed += read - passthrough;
                    await ProcessPendingAsync(pending, destination, ct).ConfigureAwait(false);
                }
            }

            Task<int>? activeRead = null;
            while (processed < postHandshakeLimit)
            {
                activeRead ??= source.ReadAsync(readBuf, 0, readBuf.Length, ct);
                if (pending.Count > 0 && !activeRead.IsCompleted)
                {
                    Task winner = await Task.WhenAny(activeRead, Task.Delay(PendingFlushIdleMs, ct)).ConfigureAwait(false);
                    if (!ReferenceEquals(winner, activeRead))
                    {
                        await FlushAllPendingAsync(pending, destination, ct).ConfigureAwait(false);
                        continue;
                    }
                }

                int read = await activeRead.ConfigureAwait(false);
                activeRead = null;
                if (read <= 0)
                {
                    await FlushAllPendingAsync(pending, destination, ct).ConfigureAwait(false);
                    return;
                }

                for (int i = 0; i < read; i++) pending.Add(readBuf[i]);
                processed += read;
                await ProcessPendingAsync(pending, destination, ct).ConfigureAwait(false);
            }

            await FlushAllPendingAsync(pending, destination, ct).ConfigureAwait(false);
            await source.CopyToAsync(destination, ct).ConfigureAwait(false);
        }

        private static async Task FlushAllPendingAsync(List<byte> pending, Stream destination, CancellationToken ct)
        {
            if (pending.Count == 0) return;
            await destination.WriteAsync(pending.ToArray(), ct).ConfigureAwait(false);
            await destination.FlushAsync(ct).ConfigureAwait(false);
            pending.Clear();
        }

        private async Task ProcessPendingAsync(List<byte> pending, Stream destination, CancellationToken ct)
        {
            ReplaceAllChunkAware(pending, _placeholderBytes, _secretBytes);

            int keepTail = LongestMatchingPrefixTail(pending, _placeholderBytes);
            int flushCount = pending.Count - keepTail;
            if (flushCount > 0)
            {
                byte[] outChunk = new byte[flushCount];
                pending.CopyTo(0, outChunk, 0, flushCount);
                pending.RemoveRange(0, flushCount);
                await destination.WriteAsync(outChunk, ct).ConfigureAwait(false);
                await destination.FlushAsync(ct).ConfigureAwait(false);
            }
        }

        private static bool IsRtmpType3ContinuationHeader(byte b) => b >= 0xC2;

        internal static int ReplaceAllChunkAware(List<byte> data, byte[] pattern, byte[] replacement)
        {
            if (pattern.Length == 0 || pattern.Length != replacement.Length || data.Count < pattern.Length)
                return 0;

            int replacements = 0;
            int i = 0;
            while (i <= data.Count - pattern.Length)
            {
                if (data[i] != pattern[0])
                {
                    i++;
                    continue;
                }

                int p = 0;
                int pos = i;
                byte chunkHeaderByte = 0;
                int lastSkipPatternIndex = -1;
                while (p < pattern.Length && pos < data.Count)
                {
                    byte b = data[pos];
                    if (b == pattern[p])
                    {
                        p++;
                        pos++;
                        continue;
                    }

                    // Permitir cabecera RTMP tipo 3 (0xC2..0xFF) intercalada en límites de chunk de 128 B.
                    if (p > 0 && IsRtmpType3ContinuationHeader(b) &&
                        (chunkHeaderByte == 0 || chunkHeaderByte == b) &&
                        (lastSkipPatternIndex < 0 || (p - lastSkipPatternIndex) >= 128))
                    {
                        chunkHeaderByte = b;
                        lastSkipPatternIndex = p;
                        pos++;
                        continue;
                    }

                    break;
                }

                if (p == pattern.Length)
                {
                    int wp = 0;
                    int wpos = i;
                    while (wp < pattern.Length)
                    {
                        if (wp > 0 && IsRtmpType3ContinuationHeader(data[wpos]))
                        {
                            wpos++;
                            continue;
                        }
                        data[wpos] = replacement[wp];
                        wp++;
                        wpos++;
                    }
                    replacements++;
                    i = wpos;
                }
                else
                {
                    i++;
                }
            }

            return replacements;
        }

        internal static int LongestMatchingPrefixTail(List<byte> data, byte[] pattern)
        {
            if (pattern.Length <= 1 || data.Count == 0)
                return 0;

            int maxChunkHeaders = (pattern.Length / 128) + 1;
            int maxTail = Math.Min(data.Count, pattern.Length - 1 + maxChunkHeaders);
            for (int len = maxTail; len > 0; len--)
            {
                int start = data.Count - len;
                if (data[start] != pattern[0])
                    continue;

                int p = 0;
                int pos = start;
                byte chunkHeaderByte = 0;
                int lastSkipPatternIndex = -1;
                bool valid = true;
                while (pos < data.Count)
                {
                    if (p >= pattern.Length)
                    {
                        valid = false;
                        break;
                    }

                    byte b = data[pos];
                    if (b == pattern[p])
                    {
                        p++;
                        pos++;
                        continue;
                    }

                    if (p > 0 && IsRtmpType3ContinuationHeader(b) &&
                        (chunkHeaderByte == 0 || chunkHeaderByte == b) &&
                        (lastSkipPatternIndex < 0 || (p - lastSkipPatternIndex) >= 128))
                    {
                        chunkHeaderByte = b;
                        lastSkipPatternIndex = p;
                        pos++;
                        continue;
                    }

                    valid = false;
                    break;
                }

                if (valid && p > 0 && p < pattern.Length)
                    return len;
            }
            return 0;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            try { _listener.Stop(); } catch { }
            _cts.Dispose();
        }
    }
}
