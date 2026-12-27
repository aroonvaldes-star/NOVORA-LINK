using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NOVORA.Linux.VisionEngine;

/// <summary>
/// Exposes Android's incoming microphone PCM stream as a real PulseAudio / PipeWire input
/// device on Linux (<c>NOVORA_Microfono_Telefono</c>) using <c>module-pipe-source</c>, so
/// PC apps (Discord, OBS, browsers, system sound settings) detect it as a microphone.
/// </summary>
internal sealed class LinuxVirtualMicrophone : IDisposable
{
    private const int OpenWriteOnly = 1;
    private const int OpenNonBlock = 2048; // O_NONBLOCK on Linux x86_64/arm64
    private const int ErrnoAgain = 11;
    private const int ErrnoPipe = 32;
    private const int PactlTimeoutMs = 3000;
    private const int PactlUnloadTimeoutMs = 2000;

    internal const int FrameBytes = 4; // Stereo S16LE: 2 channels * 2 bytes/sample.
    public const string SourceName = "novora_phone_mic";
    public const string DeviceDescription = "NOVORA_Microfono_Telefono";

    private readonly object _fdGate = new();
    private readonly string _fifoPath;
    private readonly string? _moduleId;
    private readonly byte[] _carry = new byte[FrameBytes - 1];
    private int _carryCount;
    private byte[]? _writeBuffer;
    private int _fd = -1;
    private bool _disposed;

    public bool IsActive
    {
        get
        {
            lock (_fdGate)
                return !_disposed && _moduleId is not null && _fd >= 0;
        }
    }

    private LinuxVirtualMicrophone(string fifoPath, string? moduleId, int fd)
    {
        _fifoPath = fifoPath;
        _moduleId = moduleId;
        _fd = fd;
    }

    internal static int AlignFrameLength(int length) =>
        length <= 0 ? 0 : length - (length % FrameBytes);

    internal static int BuildAlignedChunk(
        ReadOnlySpan<byte> carry,
        ReadOnlySpan<byte> pcm,
        ref byte[]? scratch)
    {
        int alignedInput = AlignFrameLength(pcm.Length);
        int total = carry.Length + alignedInput;
        if (total == 0)
            return 0;
        if (scratch is null || scratch.Length < total)
            scratch = new byte[total];
        if (!carry.IsEmpty)
            carry.CopyTo(scratch);
        if (alignedInput > 0)
            pcm.Slice(0, alignedInput).CopyTo(scratch.AsSpan(carry.Length, alignedInput));
        return total;
    }

    internal static int ComputeTrailingCarry(
        ReadOnlySpan<byte> chunk,
        int written,
        Span<byte> carryDestination)
    {
        int clampedWritten = Math.Clamp(written, 0, chunk.Length);
        int remaining = chunk.Length - clampedWritten;
        int carryLength = remaining % FrameBytes;
        if (carryLength > 0)
            chunk.Slice(clampedWritten, carryLength).CopyTo(carryDestination);
        return carryLength;
    }

    public static LinuxVirtualMicrophone? TryCreate()
    {
        if (!OperatingSystem.IsLinux())
            return null;

        string fifo = Path.Combine(Path.GetTempPath(), $"novora-phone-mic-{Environment.ProcessId}-{Guid.NewGuid():N}.fifo");
        string? moduleId = null;
        int fd = -1;
        try
        {
            if (mkfifo(fifo, 0x180) != 0) // 0600 octal
                return null;

            string? pactl = ResolvePactl();
            if (pactl is null)
            {
                TryDeleteFifo(fifo);
                return null;
            }

            string sourceName = $"{SourceName}_{Environment.ProcessId}";
            (bool loaded, string stdout) = RunPactl(pactl, new[]
            {
                "load-module",
                "module-pipe-source",
                $"source_name={sourceName}",
                $"file={fifo}",
                "format=s16le",
                "rate=48000",
                "channels=2",
                $"source_properties=device.description={DeviceDescription} device.icon_name=audio-input-microphone"
            }, PactlTimeoutMs);
            if (!loaded || string.IsNullOrWhiteSpace(stdout))
            {
                TryDeleteFifo(fifo);
                return null;
            }
            moduleId = stdout;

            // Open non-blocking write end after PipeWire/PulseAudio attaches the reader.
            fd = open(fifo, OpenWriteOnly | OpenNonBlock);
            if (fd < 0)
            {
                UnloadModule(pactl, moduleId);
                TryDeleteFifo(fifo);
                return null;
            }

            return new LinuxVirtualMicrophone(fifo, moduleId, fd);
        }
        catch
        {
            if (fd >= 0) { try { _ = close(fd); } catch { } }
            if (moduleId is not null && ResolvePactl() is { } pactl) UnloadModule(pactl, moduleId);
            TryDeleteFifo(fifo);
            return null;
        }
    }

    public void Write(ReadOnlySpan<byte> pcm)
    {
        lock (_fdGate)
        {
            if (_disposed || _fd < 0)
                return;

            int total = BuildAlignedChunk(_carry.AsSpan(0, _carryCount), pcm, ref _writeBuffer);
            if (total == 0 || _writeBuffer is null)
                return;

            int offset = 0;
            GCHandle pinned = GCHandle.Alloc(_writeBuffer, GCHandleType.Pinned);
            try
            {
                IntPtr baseAddress = pinned.AddrOfPinnedObject();
                while (offset < total)
                {
                    nint written = write(_fd, baseAddress + offset, (nuint)(total - offset));
                    if (written > 0)
                    {
                        offset += (int)written;
                        continue;
                    }
                    int errno = Marshal.GetLastPInvokeError();
                    if (errno == ErrnoAgain || errno == ErrnoPipe)
                        break; // Never block VE audio thread if PipeWire buffer is full or reader detached.
                    break;
                }
            }
            finally
            {
                pinned.Free();
            }

            _carryCount = ComputeTrailingCarry(_writeBuffer.AsSpan(0, total), offset, _carry);
        }
    }

    public void Dispose()
    {
        lock (_fdGate)
        {
            if (_disposed)
                return;
            _disposed = true;
            int fd = _fd;
            _fd = -1;
            _carryCount = 0;
            if (fd >= 0)
            {
                try { _ = close(fd); } catch { }
            }
        }

        if (_moduleId is not null && ResolvePactl() is { } pactl)
            UnloadModule(pactl, _moduleId);
        TryDeleteFifo(_fifoPath);
    }

    private static string? ResolvePactl()
    {
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(dir, "pactl");
            if (File.Exists(candidate)) return candidate;
        }
        return File.Exists("/usr/bin/pactl") ? "/usr/bin/pactl" : null;
    }

    private static (bool Succeeded, string Stdout) RunPactl(string pactl, IReadOnlyList<string> arguments, int timeoutMs = PactlTimeoutMs)
    {
        var info = new ProcessStartInfo(pactl)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
            info.ArgumentList.Add(argument);

        using Process? process = Process.Start(info);
        if (process is null)
            return (false, string.Empty);

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            try { process.WaitForExit(500); } catch { }
            try { Task.WaitAll(new Task[] { stdoutTask, stderrTask }, 250); } catch { }
            return (false, string.Empty);
        }

        try
        {
            if (!Task.WaitAll(new Task[] { stdoutTask, stderrTask }, 500))
                return (false, string.Empty);
        }
        catch
        {
            return (false, string.Empty);
        }

        string stdout = stdoutTask.IsCompletedSuccessfully ? stdoutTask.Result.Trim() : string.Empty;
        return (process.ExitCode == 0, stdout);
    }

    private static void UnloadModule(string pactl, string moduleId)
    {
        try
        {
            _ = RunPactl(pactl, new[] { "unload-module", moduleId }, PactlUnloadTimeoutMs);
        }
        catch { }
    }

    private static void TryDeleteFifo(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int mkfifo([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, uint mode);

    [DllImport("libc", SetLastError = true)]
    private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int flags);

    [DllImport("libc", SetLastError = true)]
    private static extern nint write(int fd, IntPtr buf, nuint count);

    [DllImport("libc", SetLastError = true)]
    private static extern int close(int fd);
}
