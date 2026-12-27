using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace NOVORA.Control;

public sealed record NLControlFileMessage(string Id, string? Name = null, long Length = 0,
    string? Data = null, string? Sha256 = null, long Offset = 0,
    string? RelativePath = null);

/// <summary>Single streaming transfer owned by one authenticated control session.</summary>
public sealed class NLControlFileReceiver(string root) : IDisposable
{
    public event Action<string, long>? Received;
    public const long MaxLength = 2L * 1024 * 1024 * 1024;
    // Hexadecimal payload is ASCII-safe through both JSON envelopes: 24 KiB becomes 48 KiB.
    public const int ChunkLength = 24 * 1024;
    private readonly object _gate = new();
    private FileStream? _stream;
    private IncrementalHash? _hash;
    private string? _id, _name, _temporary;
    private long _length, _received;
    private bool _disposed;
    public static bool IsFileAction(string action) => action is "file.begin" or "file.chunk" or "file.end" or "file.cancel";

    public Task<string> HandleAsync(string action, string? json, CancellationToken ct = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!IsFileAction(action) || json is null || json.Length > 51000) throw new InvalidDataException("Mensaje de archivo inválido.");
                var message = JsonSerializer.Deserialize<NLControlFileMessage>(json) ?? throw new InvalidDataException("Mensaje vacío.");
                if (!Guid.TryParseExact(message.Id, "N", out _)) throw new InvalidDataException("Identificador inválido.");
                if (action == "file.begin")
                {
                    if (_stream is not null) throw new InvalidOperationException("Ya hay una transferencia activa.");
                    if (message.Length < 0 || message.Length > MaxLength) throw new InvalidDataException("El máximo por archivo es 2 GiB.");
                    _name = NLControlFileStorage.SafeName(message.Name ?? "");
                    Directory.CreateDirectory(root);
                    if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("La carpeta NOVORA no puede ser un enlace.");
                    _temporary = Path.Combine(root, ".novora-" + Guid.NewGuid().ToString("N") + ".partial");
                    _stream = new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, ChunkLength);
                    _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    _id = message.Id; _length = message.Length; _received = 0;
                    return Task.FromResult("Recepción preparada.");
                }
                if (message.Id != _id || _stream is null) throw new InvalidOperationException("La transferencia ya no está activa.");
                if (action == "file.cancel") { Reset(); return Task.FromResult("Transferencia cancelada."); }
                if (action == "file.chunk")
                {
                    if (message.Data is null || message.Data.Length > ChunkLength * 2 || message.Offset != _received)
                        throw new InvalidDataException("Bloque fuera de secuencia.");
                    byte[] data;
                    try { data = Convert.FromHexString(message.Data); }
                    catch (FormatException) { throw new InvalidDataException("Bloque hexadecimal inválido."); }
                    if (data.Length == 0 || _received + data.Length > _length) throw new InvalidDataException("Tamaño de bloque inválido.");
                    _stream.Write(data); _hash!.AppendData(data); _received += data.Length;
                    return Task.FromResult("Bloque recibido.");
                }
                if (_received != _length || message.Sha256 is null || message.Sha256.Length != 64 ||
                    !string.Equals(Convert.ToHexString(_hash!.GetHashAndReset()), message.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("El archivo está incompleto o no coincide su SHA-256.");
                _stream.Flush(true); _stream.Dispose(); _stream = null;
                string destination = NLControlFileStorage.Commit(_temporary!, root, _name!);
                long completedLength = _length;
                _temporary = null; Reset();
                Received?.Invoke(destination, completedLength);
                return Task.FromResult("Guardado en " + destination);
            }
            catch { Reset(); throw; }
        }
    }
    private void Reset()
    {
        _stream?.Dispose(); _stream = null; _hash?.Dispose(); _hash = null;
        if (_temporary is { } path) { try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        _temporary = _id = _name = null; _received = _length = 0;
    }
    public void Dispose() { lock (_gate) { Reset(); _disposed = true; } }
}

#if !NOVORA_NO_CONTROL_CLIENT
public static class NLControlFileSender
{
    public static async Task<string> SendAsync(Stream source, string name, long length,
        Func<string, string, Task<NLControlReply>> send, IProgress<long>? progress = null,
        CancellationToken ct = default, string? relativePath = null)
    {
        NLControlFileStorage.SafeName(name);
        if (length < 0 || length > NLControlFileReceiver.MaxLength) throw new InvalidDataException("Se requiere un tamaño conocido de hasta 2 GiB.");
        string id = Guid.NewGuid().ToString("N");
        async Task<string> Request(string action, NLControlFileMessage value)
        {
            var reply = await send(action, JsonSerializer.Serialize(value));
            if (!reply.Success) throw new IOException(reply.Message);
            return reply.Message;
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            await Request("file.begin", new(id, name, length, RelativePath: relativePath));
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[NLControlFileReceiver.ChunkLength];
            long offset = 0;
            while (true)
            {
                int count = await source.ReadAsync(buffer, ct);
                if (count == 0) break;
                if (offset + count > length) throw new IOException("El archivo cambió durante el envío.");
                hash.AppendData(buffer, 0, count);
                await Request("file.chunk", new(id, Data: Convert.ToHexString(buffer.AsSpan(0, count)), Offset: offset));
                offset += count; progress?.Report(offset); ct.ThrowIfCancellationRequested();
            }
            if (offset != length) throw new IOException("El tamaño del archivo cambió.");
            return await Request("file.end", new(id, Sha256: Convert.ToHexString(hash.GetHashAndReset())));
        }
        catch { try { await Request("file.cancel", new(id)); } catch { } throw; }
    }
}
#endif

/// <summary>Queue of PC-side files that Android pulls over the authenticated control channel without VisionEngine.</summary>
public sealed class NLControlFileOutbox : IDisposable
{
    private readonly object _gate = new();
    private readonly Queue<(string Path, string Name)> _queue = new();
    private FileStream? _stream;
    private IncrementalHash? _hash;
    private string? _id, _name, _path;
    private long _length, _sent;
    private bool _disposed;

    public static bool IsPullAction(string action) =>
        action is "file.pull.begin" or "file.pull.chunk" or "file.pull.end" or "file.pull.cancel";

    public int Count
    {
        get { lock (_gate) { return _queue.Count; } }
    }

    public int Enqueue(IEnumerable<string> paths)
    {
        int added = 0;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            foreach (string raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw)) continue;
                var info = new FileInfo(raw);
                if (info.Length < 0 || info.Length > NLControlFileReceiver.MaxLength) continue;
                string safeName = NLControlFileStorage.SafeName(info.Name);
                _queue.Enqueue((info.FullName, safeName));
                added++;
            }
        }
        return added;
    }

    public Task<string> HandlePullAsync(string action, string? json, CancellationToken ct = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ct.ThrowIfCancellationRequested();
            if (action == "file.pull.begin")
            {
                ResetActive();
                while (_queue.Count > 0)
                {
                    var next = _queue.Peek();
                    if (!File.Exists(next.Path))
                    {
                        _queue.Dequeue();
                        continue;
                    }
                    _stream = new FileStream(next.Path, FileMode.Open, FileAccess.Read, FileShare.Read, NLControlFileReceiver.ChunkLength);
                    _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    _id = Guid.NewGuid().ToString("N");
                    _path = next.Path;
                    _name = next.Name;
                    _length = _stream.Length;
                    _sent = 0;
                    return Task.FromResult(JsonSerializer.Serialize(new NLControlFileMessage(_id, _name, _length)));
                }
                return Task.FromResult("");
            }

            if (json is null || json.Length > 51000) throw new InvalidDataException("Mensaje de archivo inválido.");
            var message = JsonSerializer.Deserialize<NLControlFileMessage>(json) ?? throw new InvalidDataException("Mensaje vacío.");
            if (message.Id != _id || _stream is null) throw new InvalidOperationException("No hay transferencia activa.");

            if (action == "file.pull.cancel")
            {
                if (_queue.Count > 0 && _queue.Peek().Path == _path) _queue.Dequeue();
                ResetActive();
                return Task.FromResult("Transferencia cancelada.");
            }

            if (action == "file.pull.chunk")
            {
                if (message.Offset != _sent) throw new InvalidDataException("Offset fuera de secuencia.");
                byte[] buffer = new byte[NLControlFileReceiver.ChunkLength];
                int read = _stream.Read(buffer, 0, buffer.Length);
                if (read > 0)
                {
                    _hash!.AppendData(buffer, 0, read);
                    _sent += read;
                }
                string hex = read > 0 ? Convert.ToHexString(buffer.AsSpan(0, read)) : string.Empty;
                return Task.FromResult(JsonSerializer.Serialize(new NLControlFileMessage(_id, Data: hex, Offset: _sent - read)));
            }

            if (action == "file.pull.end")
            {
                string sha = Convert.ToHexString(_hash!.GetHashAndReset());
                if (_queue.Count > 0 && _queue.Peek().Path == _path) _queue.Dequeue();
                ResetActive();
                return Task.FromResult(JsonSerializer.Serialize(new NLControlFileMessage(message.Id, Sha256: sha, Length: _length)));
            }

            throw new InvalidDataException("Acción de archivo desconocida.");
        }
    }

    private void ResetActive()
    {
        _stream?.Dispose(); _stream = null;
        _hash?.Dispose(); _hash = null;
        _id = _name = _path = null;
        _length = _sent = 0;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            ResetActive();
            _queue.Clear();
            _disposed = true;
        }
    }
}
