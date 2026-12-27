using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NOVORA.Streaming;

namespace NOVORA.Linux.Streaming;

/// <summary>
/// Captura frames BGRA en vivo en Linux sin paquetes NuGet adicionales para fuentes externas
/// de LIVE/REC (Portal Wayland ScreenCast + PipeWire/GStreamer para Escritorio/Ventana en Wayland,
/// o ffmpeg x11grab/v4l2 para Escritorio/Ventana en X11 y Cámaras/Capturadoras).
/// Mantiene un búfer doble thread-safe con el último frame y expone salida tanto BGRA como RGBA
/// (compatible con <see cref="NLStreamFrameProvider"/> y <c>PixelFormat.Rgba8888</c>).
/// </summary>
public sealed class LinuxStreamCaptureProvider : IDisposable
{
    public const string WaylandPortalMonitorInput = NLStreamingService.WaylandPortalMonitorInput;
    public const string WaylandPortalWindowInput = NLStreamingService.WaylandPortalWindowInput;
    private const string ReadyPrefix = "NOVORA_CAPTURE_READY";
    private const string ErrorPrefix = "NOVORA_CAPTURE_ERROR";
    private static readonly TimeSpan PortalReadyTimeout = TimeSpan.FromSeconds(60);

    private static readonly Regex VideoSizePattern = new(
        @"^\d+x\d+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal const string WaylandPortalScript = """
import json
import os
import shutil
import signal
import subprocess
import sys
import uuid

import gi
gi.require_version("Gio", "2.0")
gi.require_version("GLib", "2.0")
from gi.repository import Gio, GLib

PORTAL_BUS = "org.freedesktop.portal.Desktop"
PORTAL_PATH = "/org/freedesktop/portal/desktop"
SCREENCAST_IFACE = "org.freedesktop.portal.ScreenCast"
REQUEST_IFACE = "org.freedesktop.portal.Request"
SESSION_IFACE = "org.freedesktop.portal.Session"


def fail(msg, code=1):
    sys.stderr.write(f"NOVORA_CAPTURE_ERROR {msg}\n")
    sys.stderr.flush()
    sys.exit(code)


def clamp_even_size(raw_w, raw_h, max_w=1920, max_h=1080):
    try:
        w = int(raw_w)
        h = int(raw_h)
    except Exception:
        return 1280, 720
    if w < 2 or h < 2:
        return 1280, 720
    if w > max_w or h > max_h:
        scale = min(max_w / float(w), max_h / float(h))
        w = int(round(w * scale))
        h = int(round(h * scale))
    w = max(2, min(max_w, w) & ~1)
    h = max(2, min(max_h, h) & ~1)
    return w, h


def portal_request(bus, sender, method, params, handle_token, timeout_sec=55):
    expected_path = f"/org/freedesktop/portal/desktop/request/{sender}/{handle_token}"
    loop = GLib.MainLoop()
    state = {"done": False, "response": 2, "results": {}, "timed_out": False}
    timeout_active = [True]
    subs = []

    def on_response(_conn, _sender, _path, _iface, _sig, parameters, *_extra):
        if state["done"]:
            return
        resp, res = parameters.unpack()
        state["done"] = True
        state["response"] = int(resp)
        state["results"] = res if isinstance(res, dict) else {}
        if loop.is_running():
            loop.quit()

    def on_timeout():
        timeout_active[0] = False
        if not state["done"]:
            state["done"] = True
            state["timed_out"] = True
            if loop.is_running():
                loop.quit()
        return False

    subs.append(bus.signal_subscribe(
        PORTAL_BUS, REQUEST_IFACE, "Response", expected_path,
        None, Gio.DBusSignalFlags.NONE, on_response, None
    ))
    timeout_id = GLib.timeout_add_seconds(timeout_sec, on_timeout)
    try:
        reply = bus.call_sync(
            PORTAL_BUS, PORTAL_PATH, SCREENCAST_IFACE, method,
            params, GLib.VariantType("(o)"), Gio.DBusCallFlags.NONE, 30000, None
        )
        actual_path = reply.unpack()[0]
        if actual_path != expected_path and not state["done"]:
            subs.append(bus.signal_subscribe(
                PORTAL_BUS, REQUEST_IFACE, "Response", actual_path,
                None, Gio.DBusSignalFlags.NONE, on_response, None
            ))
        if not state["done"]:
            loop.run()
    finally:
        if timeout_active[0]:
            GLib.source_remove(timeout_id)
        for sub_id in subs:
            try:
                bus.signal_unsubscribe(sub_id)
            except Exception:
                pass

    if state["timed_out"]:
        fail("Tiempo de espera agotado esperando respuesta del portal Wayland.", 4)
    return state["response"], state["results"]


def main():
    source_type = int(sys.argv[1]) if len(sys.argv) > 1 else 1
    fps = max(1, min(60, int(sys.argv[2]) if len(sys.argv) > 2 else 30))

    if not shutil.which("gst-launch-1.0"):
        fail("gst-launch-1.0 no está instalado. Instala GStreamer y el plugin pipewiresrc.", 5)

    try:
        bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
    except Exception as exc:
        fail(f"No se pudo conectar al bus de sesión D-Bus: {exc}")

    unique_name = bus.get_unique_name() or ""
    sender = unique_name.lstrip(":").replace(".", "_")
    if not sender:
        fail("No se pudo obtener el identificador D-Bus de la sesión.")

    req1 = f"novora_req_{uuid.uuid4().hex[:12]}"
    sess_tok = f"novora_sess_{uuid.uuid4().hex[:12]}"
    resp, res = portal_request(
        bus, sender, "CreateSession",
        GLib.Variant("(a{sv})", ({
            "handle_token": GLib.Variant("s", req1),
            "session_handle_token": GLib.Variant("s", sess_tok),
        },)),
        req1,
        timeout_sec=20,
    )
    if resp != 0:
        fail(f"CreateSession rechazado por el portal Wayland (código {resp}).", 2)
    session_handle = res.get("session_handle") or f"/org/freedesktop/portal/desktop/session/{sender}/{sess_tok}"

    req2 = f"novora_req_{uuid.uuid4().hex[:12]}"
    resp, _ = portal_request(
        bus, sender, "SelectSources",
        GLib.Variant("(oa{sv})", (session_handle, {
            "handle_token": GLib.Variant("s", req2),
            "types": GLib.Variant("u", source_type),
            "multiple": GLib.Variant("b", False),
            "cursor_mode": GLib.Variant("u", 2),
        })),
        req2,
        timeout_sec=20,
    )
    if resp != 0:
        fail(f"SelectSources rechazado por el portal Wayland (código {resp}).", 2)

    req3 = f"novora_req_{uuid.uuid4().hex[:12]}"
    resp, res = portal_request(
        bus, sender, "Start",
        GLib.Variant("(osa{sv})", (session_handle, "", {
            "handle_token": GLib.Variant("s", req3),
        })),
        req3,
        timeout_sec=58,
    )
    if resp == 1:
        fail("Selección cancelada por el usuario en el portal Wayland.", 2)
    if resp != 0:
        fail(f"Start falló en el portal Wayland (código {resp}).", 3)

    streams = res.get("streams") or []
    if not streams:
        fail("El portal Wayland no devolvió ningún flujo PipeWire.", 3)

    node_id, props = streams[0]
    props = props if isinstance(props, dict) else {}
    raw_size = props.get("size")
    if isinstance(raw_size, (tuple, list)) and len(raw_size) == 2:
        w, h = clamp_even_size(raw_size[0], raw_size[1])
    else:
        w, h = 1280, 720

    reply, out_fd_list = bus.call_with_unix_fd_list_sync(
        PORTAL_BUS, PORTAL_PATH, SCREENCAST_IFACE, "OpenPipeWireRemote",
        GLib.Variant("(oa{sv})", (session_handle, {})),
        GLib.VariantType("(h)"), Gio.DBusCallFlags.NONE, 20000, None, None
    )
    if out_fd_list is None:
        fail("OpenPipeWireRemote no devolvió un descriptor de archivo PipeWire.", 3)

    fd_index = reply.unpack()[0]
    fd = out_fd_list.get(fd_index)
    os.set_inheritable(fd, True)

    header = json.dumps({"width": w, "height": h, "nodeId": int(node_id)}, separators=(",", ":"))
    sys.stderr.write(f"NOVORA_CAPTURE_READY {header}\n")
    sys.stderr.flush()

    cmd = [
        "gst-launch-1.0", "-q",
        "pipewiresrc", f"fd={fd}", f"path={int(node_id)}",
        "do-timestamp=true", "always-copy=true", "keepalive-time=1000",
        "!", "queue", "leaky=downstream", "max-size-buffers=2", "max-size-bytes=0", "max-size-time=0",
        "!", "videorate", "drop-only=true", f"max-rate={fps}",
        "!", "videoconvert", "n-threads=0",
        "!", "videoscale", "n-threads=0",
        "!", f"video/x-raw,format=RGBA,width={w},height={h}",
        "!", "fdsink", "fd=1", "sync=false",
    ]

    proc = subprocess.Popen(cmd, pass_fds=(fd,))

    def handle_stop(_signum, _frame):
        try:
            proc.terminate()
        except Exception:
            pass

    signal.signal(signal.SIGTERM, handle_stop)
    signal.signal(signal.SIGINT, handle_stop)

    try:
        rc = proc.wait()
    finally:
        try:
            os.close(fd)
        except OSError:
            pass
        try:
            bus.call_sync(
                PORTAL_BUS, session_handle, SESSION_IFACE, "Close",
                None, None, Gio.DBusCallFlags.NONE, 2000, None
            )
        except Exception:
            pass

    sys.exit(rc)


if __name__ == "__main__":
    try:
        main()
    except SystemExit:
        raise
    except Exception as exc:
        fail(str(exc), 1)
""";

    private readonly object _frameGate = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource<bool> _firstFrameTcs =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Process? _process;
    private byte[]? _latestRgba;
    private long _frameSequence;
    private int _width;
    private int _height;
    private volatile bool _running;
    private volatile string? _lastError;
    private int _disposed;

    public NLStreamVideoSource SourceKind { get; }
    public string SourceInput { get; }
    public bool IsWaylandPortal { get; }
    public bool IsRunning => _disposed == 0 && _running;
    public int Width => Volatile.Read(ref _width);
    public int Height => Volatile.Read(ref _height);
    public bool HasFrame => Volatile.Read(ref _frameSequence) > 0;
    public string? LastError => _lastError;

    public event Action<string>? Faulted;

    private LinuxStreamCaptureProvider(
        NLStreamVideoSource sourceKind,
        string sourceInput,
        bool isWaylandPortal,
        Process process,
        int width,
        int height)
    {
        SourceKind = sourceKind;
        SourceInput = sourceInput;
        IsWaylandPortal = isWaylandPortal;
        _process = process;
        _width = width;
        _height = height;
        _running = true;
    }

    /// <summary>
    /// Detecta si la sesión actual corre bajo Wayland comprobando <c>WAYLAND_DISPLAY</c> y
    /// <c>XDG_SESSION_TYPE</c> antes que <c>DISPLAY</c> (XWayland exporta <c>DISPLAY</c>).
    /// </summary>
    internal static bool IsWaylandSession(string? waylandDisplay, string? xdgSessionType) =>
        !string.IsNullOrWhiteSpace(waylandDisplay) ||
        string.Equals(xdgSessionType?.Trim(), "wayland", StringComparison.OrdinalIgnoreCase);

    public static bool IsWaylandSession() =>
        IsWaylandSession(
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"));

    public static bool IsWaylandPortalInput(string? input) =>
        NLStreamingService.IsWaylandPortalInput(input);

    /// <summary>
    /// Parsea la línea <c>NOVORA_CAPTURE_READY {"width":W,"height":H,"nodeId":N}</c> emitida por el helper
    /// del portal Wayland, normalizando dimensiones impares a pares válidas.
    /// </summary>
    internal static bool TryParseReadyHeader(string? line, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(line))
            return false;

        string trimmed = line.Trim();
        if (!trimmed.StartsWith(ReadyPrefix, StringComparison.Ordinal))
            return false;

        string remainder = trimmed[ReadyPrefix.Length..].Trim();
        if (remainder.Length == 0 || remainder[0] != '{')
            return false;

        try
        {
            using JsonDocument doc = JsonDocument.Parse(remainder);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            if (!root.TryGetProperty("width", out JsonElement wProp) ||
                !root.TryGetProperty("height", out JsonElement hProp) ||
                wProp.ValueKind != JsonValueKind.Number ||
                hProp.ValueKind != JsonValueKind.Number ||
                !wProp.TryGetInt32(out int rawW) ||
                !hProp.TryGetInt32(out int rawH))
            {
                return false;
            }

            if (rawW is < 2 or > 7680 || rawH is < 2 or > 4320)
                return false;

            int evenW = rawW & ~1;
            int evenH = rawH & ~1;
            if (evenW < 2 || evenH < 2)
                return false;

            width = evenW;
            height = evenH;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Abre el diálogo nativo <c>org.freedesktop.portal.ScreenCast</c> (KDE/GNOME Wayland)
    /// para elegir un monitor (<see cref="NLStreamVideoSource.Desktop"/>) o ventana
    /// (<see cref="NLStreamVideoSource.Window"/>) y comienza a leer frames BGRA desde PipeWire/GStreamer.
    /// </summary>
    public static async Task<LinuxStreamCaptureProvider> StartWaylandPortalAsync(
        NLStreamVideoSource kind,
        int fps = 30,
        CancellationToken ct = default)
    {
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window))
            throw new ArgumentException("El portal Wayland solo admite Escritorio o Ventana.", nameof(kind));

        int sourceType = kind == NLStreamVideoSource.Window ? 2 : 1;
        int clampedFps = Math.Clamp(fps, 1, 60);
        string portalInput = kind == NLStreamVideoSource.Window
            ? WaylandPortalWindowInput
            : WaylandPortalMonitorInput;

        var startInfo = new ProcessStartInfo("python3")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-u");
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(WaylandPortalScript);
        startInfo.ArgumentList.Add(sourceType.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add(clampedFps.ToString(CultureInfo.InvariantCulture));

        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("No se pudo iniciar python3 para el portal Wayland.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException(
                "python3 no está disponible en el PATH para abrir el portal ScreenCast de Wayland.");
        }

        var provider = new LinuxStreamCaptureProvider(kind, portalInput, isWaylandPortal: true, process, 0, 0);
        var readyTcs = new TaskCompletionSource<(int Width, int Height)>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = Task.Run(() => provider.PumpStderrAsync(process, readyTcs, provider._cts.Token));

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, provider._cts.Token);
            (int width, int height) = await readyTcs.Task
                .WaitAsync(PortalReadyTimeout, linked.Token)
                .ConfigureAwait(false);

            Volatile.Write(ref provider._width, width);
            Volatile.Write(ref provider._height, height);
            _ = Task.Run(() => provider.PumpRgbaStdoutAsync(process, width, height, provider._cts.Token));
            return provider;
        }
        catch (TimeoutException)
        {
            provider.Dispose();
            throw new InvalidOperationException(
                "Tiempo de espera agotado (60 s) esperando la selección en el portal Wayland.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            provider.Dispose();
            throw;
        }
        catch
        {
            provider.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Inicia una captura BGRA con ffmpeg para X11 (<c>x11grab</c> Escritorio/Ventana) o cámara V4L2 (<c>/dev/video*</c>).
    /// </summary>
    public static LinuxStreamCaptureProvider StartFfmpegCapture(
        NLStreamVideoSource kind,
        string? sourceInput,
        int targetWidth = 1280,
        int targetHeight = 720,
        int fps = 15)
    {
        if (kind is not (NLStreamVideoSource.Desktop or NLStreamVideoSource.Window or NLStreamVideoSource.Camera))
            throw new ArgumentException("Solo se admite captura ffmpeg para Escritorio, Ventana o Cámara.", nameof(kind));

        int evenW = Math.Clamp(targetWidth & ~1, 64, 1920);
        int evenH = Math.Clamp(targetHeight & ~1, 64, 1080);
        int clampedFps = Math.Clamp(fps, 1, 60);
        string cleanInput = sourceInput?.Trim() ?? "";
        if (cleanInput.StartsWith('-') || cleanInput.Any(char.IsControl))
            throw new InvalidOperationException("El identificador de fuente contiene caracteres no válidos.");

        string executable = Environment.GetEnvironmentVariable("NOVORA_FFMPEG") is { Length: > 0 } custom
            ? custom
            : "ffmpeg";

        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true
        };

        info.ArgumentList.Add("-hide_banner");
        info.ArgumentList.Add("-loglevel");
        info.ArgumentList.Add("error");

        switch (kind)
        {
            case NLStreamVideoSource.Desktop:
            {
                string? videoSize = null;
                string display;
                if (!string.IsNullOrWhiteSpace(cleanInput))
                {
                    int pipe = cleanInput.IndexOf('|');
                    if (pipe > 0 && pipe < cleanInput.Length - 1)
                    {
                        display = NormalizeX11Display(cleanInput[..pipe].Trim());
                        videoSize = cleanInput[(pipe + 1)..].Trim();
                    }
                    else
                    {
                        display = NormalizeX11Display(cleanInput);
                    }
                }
                else
                {
                    display = ResolveX11Display();
                }

                info.ArgumentList.Add("-f");
                info.ArgumentList.Add("x11grab");
                info.ArgumentList.Add("-framerate");
                info.ArgumentList.Add(clampedFps.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrWhiteSpace(videoSize) && VideoSizePattern.IsMatch(videoSize))
                {
                    info.ArgumentList.Add("-video_size");
                    info.ArgumentList.Add(videoSize);
                }
                info.ArgumentList.Add("-i");
                info.ArgumentList.Add(display);
                break;
            }

            case NLStreamVideoSource.Window:
            {
                if (string.IsNullOrWhiteSpace(cleanInput))
                    throw new InvalidOperationException("Indica el ID de ventana X11 (0x...) para capturar.");
                string display = ResolveX11Display();
                info.ArgumentList.Add("-f");
                info.ArgumentList.Add("x11grab");
                info.ArgumentList.Add("-framerate");
                info.ArgumentList.Add(clampedFps.ToString(CultureInfo.InvariantCulture));
                info.ArgumentList.Add("-window_id");
                info.ArgumentList.Add(cleanInput);
                info.ArgumentList.Add("-i");
                info.ArgumentList.Add(display);
                break;
            }

            case NLStreamVideoSource.Camera:
            {
                string device = string.IsNullOrWhiteSpace(cleanInput) ? "/dev/video0" : cleanInput;
                info.ArgumentList.Add("-f");
                info.ArgumentList.Add("v4l2");
                info.ArgumentList.Add("-framerate");
                info.ArgumentList.Add(clampedFps.ToString(CultureInfo.InvariantCulture));
                info.ArgumentList.Add("-i");
                info.ArgumentList.Add(device);
                break;
            }
        }

        string vf = FormattableString.Invariant(
            $"scale={evenW}:{evenH}:force_original_aspect_ratio=decrease,pad={evenW}:{evenH}:(ow-iw)/2:(oh-ih)/2");
        info.ArgumentList.Add("-vf");
        info.ArgumentList.Add(vf);
        info.ArgumentList.Add("-pix_fmt");
        info.ArgumentList.Add("rgba");
        info.ArgumentList.Add("-r");
        info.ArgumentList.Add(clampedFps.ToString(CultureInfo.InvariantCulture));
        info.ArgumentList.Add("-f");
        info.ArgumentList.Add("rawvideo");
        info.ArgumentList.Add("pipe:1");

        Process process;
        try
        {
            process = Process.Start(info)
                ?? throw new InvalidOperationException("No se pudo iniciar ffmpeg para la vista previa.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException("ffmpeg no está instalado o no está en el PATH.");
        }

        var provider = new LinuxStreamCaptureProvider(kind, cleanInput, isWaylandPortal: false, process, evenW, evenH);
        _ = Task.Run(() => provider.PumpStderrAsync(process, readyTcs: null, provider._cts.Token));
        _ = Task.Run(() => provider.PumpRgbaStdoutAsync(process, evenW, evenH, provider._cts.Token));
        return provider;
    }

    /// <summary>
    /// Espera hasta que llegue el primer frame real desde el proceso de captura o hasta agotar <paramref name="timeout"/>.
    /// </summary>
    public async Task<bool> WaitForFirstFrameAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        if (HasFrame)
            return true;

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
            return await _firstFrameTcs.Task.WaitAsync(timeout, linked.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return HasFrame;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Devuelve una copia thread-safe del último frame capturado convertido a BGRA.
    /// </summary>
    public bool TryGetLatestFrame(out byte[] bgra, out int width, out int height)
    {
        lock (_frameGate)
        {
            if (_frameSequence == 0 || _latestRgba is null || _width < 2 || _height < 2)
            {
                bgra = Array.Empty<byte>();
                width = 0;
                height = 0;
                return false;
            }

            width = _width;
            height = _height;
            bgra = new byte[_latestRgba.Length];
            SwapRedBlue(_latestRgba, bgra, _latestRgba.Length);
            return true;
        }
    }

    /// <summary>
    /// Devuelve el último frame convertido a RGBA8888 siguiendo el contrato <see cref="NLStreamFrameProvider"/>
    /// (compatible con <see cref="NLStreamingService"/> y <c>PixelFormat.Rgba8888</c>).
    /// </summary>
    public bool TryGetLatestRgbaFrame(
        ref long lastSequence,
        ref byte[]? rgbaBuffer,
        out int width,
        out int height,
        out bool updated)
    {
        lock (_frameGate)
        {
            if (_frameSequence == 0 || _latestRgba is null || _width < 2 || _height < 2)
            {
                width = 0;
                height = 0;
                updated = false;
                return false;
            }

            width = _width;
            height = _height;
            int required = _latestRgba.Length;

            if (lastSequence == _frameSequence && rgbaBuffer is not null && rgbaBuffer.Length >= required)
            {
                updated = false;
                return true;
            }

            if (rgbaBuffer is null || rgbaBuffer.Length < required)
                rgbaBuffer = new byte[required];

            Buffer.BlockCopy(_latestRgba, 0, rgbaBuffer, 0, required);
            lastSequence = _frameSequence;
            updated = true;
            return true;
        }
    }

    private async Task PumpStderrAsync(
        Process process,
        TaskCompletionSource<(int Width, int Height)>? readyTcs,
        CancellationToken ct)
    {
        string? lastMeaningfulError = null;
        try
        {
            using StreamReader reader = process.StandardError;
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (line is null)
                    break;

                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                    continue;

                if (readyTcs is not null && !readyTcs.Task.IsCompleted && TryParseReadyHeader(trimmed, out int w, out int h))
                {
                    readyTcs.TrySetResult((w, h));
                    continue;
                }

                if (trimmed.StartsWith(ErrorPrefix, StringComparison.Ordinal))
                {
                    string err = trimmed[ErrorPrefix.Length..].Trim();
                    if (err.Length > 0)
                    {
                        lastMeaningfulError = err;
                        _lastError = err;
                    }
                    continue;
                }

                lastMeaningfulError = trimmed;
                _lastError = trimmed;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }

        if (readyTcs is not null && !readyTcs.Task.IsCompleted)
        {
            string message = !string.IsNullOrWhiteSpace(lastMeaningfulError)
                ? lastMeaningfulError
                : "El portal de captura Wayland terminó antes de entregar la señal PipeWire.";
            _lastError = message;
            readyTcs.TrySetException(new InvalidOperationException(message));
        }
    }

    private async Task PumpRgbaStdoutAsync(Process process, int width, int height, CancellationToken ct)
    {
        int frameBytes = checked(width * height * 4);
        byte[] readRgba = new byte[frameBytes];
        byte[] frontRgba = new byte[frameBytes];

        try
        {
            Stream stdout = process.StandardOutput.BaseStream;
            while (!ct.IsCancellationRequested)
            {
                if (!await ReadExactAsync(stdout, readRgba, frameBytes, ct).ConfigureAwait(false))
                    break;

                lock (_frameGate)
                {
                    (frontRgba, readRgba) = (readRgba, frontRgba);
                    _latestRgba = frontRgba;
                    _width = width;
                    _height = height;
                    _frameSequence++;
                }

                _firstFrameTcs.TrySetResult(true);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            _lastError ??= ex.Message;
        }
        finally
        {
            _running = false;
            _firstFrameTcs.TrySetResult(false);
            if (_disposed == 0 && !ct.IsCancellationRequested)
            {
                string detail = !string.IsNullOrWhiteSpace(_lastError)
                    ? _lastError!
                    : "La captura de video se detuvo.";
                Faulted?.Invoke(detail);
            }
        }
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken ct)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, count - offset), ct).ConfigureAwait(false);
            if (read <= 0)
                return false;
            offset += read;
        }
        return true;
    }

    private static void SwapRedBlue(byte[] src, byte[] dst, int byteLength)
    {
        for (int i = 0; i <= byteLength - 4; i += 4)
        {
            dst[i] = src[i + 2];
            dst[i + 1] = src[i + 1];
            dst[i + 2] = src[i];
            dst[i + 3] = src[i + 3];
        }
    }

    private static string ResolveX11Display()
    {
        string? display = Environment.GetEnvironmentVariable("DISPLAY");
        if (string.IsNullOrWhiteSpace(display))
            display = ":0.0";
        return NormalizeX11Display(display);
    }

    private static string NormalizeX11Display(string display)
    {
        string clean = display.Trim();
        int plus = clean.IndexOf('+');
        if (plus > 0)
        {
            string head = clean[..plus];
            if (!head.Contains('.'))
                return head + ".0" + clean[plus..];
            return clean;
        }
        return clean.Contains('.') ? clean : clean + ".0";
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _running = false;
        _firstFrameTcs.TrySetResult(false);

        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }

        Process? proc = Interlocked.Exchange(ref _process, null);
        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(1500);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
            }
            finally
            {
                proc.Dispose();
            }
        }

        _cts.Dispose();
    }
}
