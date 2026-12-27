using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NOVORA.Linux.Files;
using NOVORA.Linux.VisionEngine;
using AvaloniaControl = Avalonia.Controls.Control;

namespace NOVORA.Linux;

/// <summary>
/// Windows ExchangeVE on Linux: Ctrl+C / Ctrl+V in the video window, files dropped on the video
/// window or on Integración, RECIBIR CARPETA NOVORA, the per-session transfer summary and the
/// live VE measurements. Clipboard contents are never displayed, logged or stored.
/// </summary>
public sealed partial class MainWindow
{
    private readonly DispatcherTimer _veExchangeTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private LinuxVisionRuntime? _veExchangeRuntime;
    private LinuxVisionTransferSummary _veTransfers = new();
    private readonly Queue<string> _veSendQueue = new();
    private bool _veSending;
    private Button? _veReceiveFolderButton;
    private bool _veReceivingFolder;
    private TextBlock? _integrationFilesStatus;
    private Button? _integrationRestartButton;

    private void InitializeVisionExchangeVE()
    {
        _veExchangeTimer.Tick += (_, _) => SyncVisionExchangeVE();
        _veExchangeTimer.Start();
        Closed += (_, _) => { _veExchangeTimer.Stop(); AttachVisionExchangeVE(null); };
    }

    private void SyncVisionExchangeVE()
    {
        LinuxVisionRuntime? runtime = _host.VisionRuntime;
        if (!ReferenceEquals(runtime, _veExchangeRuntime)) AttachVisionExchangeVE(runtime);
        if (_veReceiveFolderButton is not null) _veReceiveFolderButton.IsEnabled = !_veReceivingFolder;
        UpdateFilesStatusVE();
    }

    /// <summary>Shows the FILES channel state in Integración: healthy, waiting, or closed with its real cause.</summary>
    private void UpdateFilesStatusVE()
    {
        LinuxVisionRuntime? runtime = _host.VisionRuntime;
        bool closed = runtime?.Files.ClosedAfterFailure == true;
        bool capturing = _host.HasVisionSession || _host.VisionRequested;
        if (_integrationFilesStatus is { } status)
        {
            bool controlReady = _host.IsUsbAuthorized || _host.IsLanAuthorized;
            status.Text = runtime is not null
                ? runtime.Files.Status
                : controlReady
                    ? "Archivos: listo por canal directo (sin motores)."
                    : "Archivos: conecta un teléfono por USB o LAN para enviar o recibir.";
            status.Foreground = Brush(closed ? "#f87171" : (runtime?.Files.IsConnected == true || controlReady) ? "#22c55e" : "#a8b7ca");
        }
        if (_integrationRestartButton is { } restart)
        {
            restart.IsEnabled = capturing;
            restart.Content = closed ? "REINICIAR CAPTURA (ARCHIVOS CERRADOS)" : "REINICIAR CAPTURA";
        }
    }

    /// <summary>Stops and restarts capture so the phone opens a fresh FILES channel. The phone must authorize again.</summary>
    private async Task RestartCaptureVEAsync()
    {
        try
        {
            SetMessage("Reiniciando captura para reconectar archivos…", "#fbbf24");
            await _host.StopVisionAsync();
            _host.RequestVision();
            SetMessage("Captura reiniciada: autoriza la captura en el teléfono para reconectar archivos.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            SetMessage("No se pudo reiniciar la captura: " + ex.Message, "#f87171");
        }
        UpdateFilesStatusVE();
    }

    private void AttachVisionExchangeVE(LinuxVisionRuntime? runtime)
    {
        if (_veExchangeRuntime is { } old)
        {
            old.ClipboardShortcut -= OnVisionClipboardShortcutVE;
            old.ClipboardReceived -= OnVisionClipboardReceivedVE;
            old.FilesDropped -= OnVisionFilesDroppedVE;
            old.Transfers.Changed -= OnVisionTransfersChangedVE;
        }
        _veExchangeRuntime = runtime;
        if (runtime is null) return;
        // "Archivos de esta sesión": a new VE session starts a new summary, as a new pairing does on Windows.
        _veTransfers = runtime.Transfers;
        runtime.ClipboardShortcut += OnVisionClipboardShortcutVE;
        runtime.ClipboardReceived += OnVisionClipboardReceivedVE;
        runtime.FilesDropped += OnVisionFilesDroppedVE;
        runtime.Transfers.Changed += OnVisionTransfersChangedVE;
        _veSendQueue.Clear();
        UpdateIntegrationSummaryVE();
    }

    private void OnVisionTransfersChangedVE() => Dispatcher.UIThread.Post(UpdateIntegrationSummaryVE);

    private void UpdateIntegrationSummaryVE()
    {
        _integrationSentSummary.Text = _veTransfers.SentText;
        _integrationReceivedSummary.Text = _veTransfers.ReceivedText;
        _integrationSentNames.Text = _veTransfers.SentNames;
        _integrationReceivedNames.Text = _veTransfers.ReceivedNames;
    }

    // ============================================================
    // CLIPBOARD (Windows VisionExchange_KeyDownVE / VisionClipboard_ChangedVE)
    // ============================================================

    private void OnVisionClipboardShortcutVE(bool copy)
    {
        if (copy)
        {
            try { _veExchangeRuntime?.RequestClipboard(); }
            catch (InvalidOperationException ex) { SetMessage("Clipboard Android → Linux: " + ex.Message, "#fbbf24"); }
            return;
        }
        _ = PasteToAndroidVEAsync();
    }

    private void OnVisionClipboardReceivedVE(string text) => Dispatcher.UIThread.Post(async () =>
    {
        bool applied = _veExchangeRuntime?.TrySetNativeClipboardText(text) == true;
        if (Clipboard is { } clipboard)
        {
            try
            {
                if (string.IsNullOrEmpty(text)) await clipboard.ClearAsync();
                else await clipboard.SetTextAsync(text);
                applied = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }
        if (applied) SetMessage("Clipboard Android → Linux actualizado.");
        else SetMessage("Clipboard Linux ocupado; cambio no aplicado.", "#fbbf24");
    });

    private async Task PasteToAndroidVEAsync()
    {
        if (_veExchangeRuntime is not { IsStreaming: true } runtime)
        {
            SetMessage("ExchangeVE requiere VisionEngine activo.", "#fbbf24");
            return;
        }
        try
        {
            IReadOnlyList<string> paths = ReadNativeClipboardPathsVE(runtime);
            if (paths.Count == 0 && Clipboard is { } avaloniaClipboard)
                paths = await ReadClipboardPathsVEAsync(avaloniaClipboard);
            if (paths.Count > 0)
            {
                QueueVisionPathsVE(paths);
                return;
            }
            string? text = runtime.TryGetNativeClipboardText();
            if (string.IsNullOrEmpty(text) && Clipboard is { } clipboard)
                text = await clipboard.GetTextAsync();
            if (string.IsNullOrEmpty(text))
            {
                SetMessage("ExchangeVE: el portapapeles no contiene contenido compatible.", "#fbbf24");
                return;
            }
            await runtime.SetClipboardAsync(text, paste: true, CancellationToken.None);
            SetMessage("ExchangeVE: contenido del portapapeles enviado.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or TimeoutException or OperationCanceledException)
        {
            SetMessage("ExchangeVE: " + ex.Message, "#f87171");
        }
    }

    private static IReadOnlyList<string> ReadNativeClipboardPathsVE(LinuxVisionRuntime runtime)
    {
        foreach (string mime in new[] { "text/uri-list", "x-special/gnome-copied-files" })
        {
            if (runtime.TryGetNativeClipboardData(mime) is { Length: > 0 } data)
            {
                List<string> paths = ClipboardDataPathsVE(data);
                if (paths.Count > 0) return paths;
            }
        }
        if (runtime.TryGetNativeClipboardText() is { Length: > 0 } text)
        {
            List<string> paths = ParseUriListVE(text, requireAll: true);
            if (paths.Count > 0) return paths;
        }
        return [];
    }

    /// <summary>Copied files from Linux file managers: Avalonia Files, text/uri-list or GNOME's copied-files list.</summary>
    private static async Task<IReadOnlyList<string>> ReadClipboardPathsVEAsync(Avalonia.Input.Platform.IClipboard clipboard)
    {
        string[] formats;
        try { formats = await clipboard.GetFormatsAsync() ?? []; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        foreach (string format in new[] { DataFormats.Files, "text/uri-list", "x-special/gnome-copied-files" })
        {
            if (!formats.Contains(format)) continue;
            object? data;
            try { data = await clipboard.GetDataAsync(format); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
            List<string> paths = ClipboardDataPathsVE(data);
            if (paths.Count > 0) return paths;
        }
        // Some managers publish only text: accept it as paths only when every line is a local file URI.
        string? text;
        try { text = await clipboard.GetTextAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
        return ParseUriListVE(text, requireAll: true);
    }

    internal static List<string> ClipboardDataPathsVE(object? data) => data switch
    {
        IEnumerable<IStorageItem> items => items.Select(item => item.TryGetLocalPath()).OfType<string>().ToList(),
        string text => ParseUriListVE(text, requireAll: false),
        byte[] bytes => ParseUriListVE(System.Text.Encoding.UTF8.GetString(bytes), requireAll: false),
        IEnumerable<string> names => names.Where(Path.IsPathFullyQualified).ToList(),
        _ => []
    };

    internal static List<string> ParseUriListVE(string? text, bool requireAll)
    {
        var paths = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return paths;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimEnd('\0');
            if (line.Length == 0 || line.StartsWith('#') || line is "copy" or "cut") continue;
            if (Uri.TryCreate(line, UriKind.Absolute, out Uri? uri) && uri.IsFile && Path.IsPathFullyQualified(uri.LocalPath))
                paths.Add(uri.LocalPath);
            else if (requireAll)
                return [];
        }
        return paths;
    }

    internal static string[] ExtractDropPathsVE(IDataObject data)
    {
        string[] files = data.GetFiles()?.Select(item => item.TryGetLocalPath()).OfType<string>().Where(Path.IsPathFullyQualified).ToArray() ?? [];
        if (files.Length > 0) return files;
        foreach (string format in new[] { DataFormats.Files, "text/uri-list", "x-special/gnome-copied-files" })
        {
            if (!data.Contains(format)) continue;
            List<string> parsed = ClipboardDataPathsVE(data.Get(format));
            if (parsed.Count > 0) return parsed.ToArray();
        }
        return [];
    }

    // ============================================================
    // FILES (Windows VisionPresentation_FilesDroppedVE / IntegrationFiles_Drop)
    // ============================================================

    private void OnVisionFilesDroppedVE(string[] paths)
    {
        SetMessage(paths.Length == 1
            ? "VisionEngine: archivo recibido para transferencia."
            : $"VisionEngine: {paths.Length} elementos recibidos para transferencia.");
        QueueVisionPathsVE(paths);
    }

    private void QueueVisionPathsVE(IReadOnlyCollection<string> paths)
    {
        if (_host.VisionRuntime is not { } runtime || !runtime.Files.IsConnected)
        {
            if (_host.IsUsbAuthorized && _host.UsbSerial is { } serial)
            {
                _ = SendFilesViaAdbAsync(serial, paths);
                return;
            }
            if (_host.IsLanAuthorized)
            {
                int queued = _host.QueueControlFiles(paths);
                if (queued > 0)
                    SetMessage(queued == 1
                        ? "Archivo en cola por canal directo (sin motores)."
                        : $"{queued} archivos en cola por canal directo (sin motores).");
                return;
            }
            string text = "Conecta un teléfono por USB o LAN para transferir archivos.";
            SetMessage(text, "#fbbf24");
            return;
        }
        foreach (string path in paths) _veSendQueue.Enqueue(path);
        if (paths.Count > 1) SetMessage($"{paths.Count} elementos agregados a la transferencia.");
        if (!_veSending) _ = DrainVisionSendQueueVEAsync(runtime);
    }

    private async Task SendFilesViaAdbAsync(string serial, IReadOnlyCollection<string> paths)
    {
        _veSending = true;
        RefreshFunctionalVisionState();
        SetMessage("Enviando archivo(s) por USB (sin motores)...");
        try
        {
            var result = await LinuxNovoraFolder.PushAsync(serial, paths, CancellationToken.None);
            if (result.Success)
            {
                foreach (string p in paths)
                    if (File.Exists(p)) _veTransfers.RecordSent(p);
                SetMessage("ExchangeVE: " + result.Message);
            }
            else
            {
                SetMessage("Archivos NOVORA: " + result.Message, "#f87171");
            }
        }
        catch (Exception ex)
        {
            SetMessage("Archivos NOVORA: " + ex.Message, "#f87171");
        }
        finally
        {
            _veSending = false;
            RefreshFunctionalVisionState();
        }
    }

    private async Task DrainVisionSendQueueVEAsync(LinuxVisionRuntime runtime)
    {
        _veSending = true;
        using var stop = new CancellationTokenSource();
        bool ownsCancel = _veTransfer is null;
        if (ownsCancel) _veTransfer = stop;
        RefreshFunctionalVisionState();
        try
        {
            while (_veSendQueue.TryDequeue(out string? path))
            {
                if (!ReferenceEquals(runtime, _host.VisionRuntime)) break;
                CancellationToken token = ownsCancel ? stop.Token : _veTransfer?.Token ?? stop.Token;
                await runtime.Files.SendAsync(path, token);
            }
            SetMessage("ExchangeVE: transferencia completada.");
        }
        catch (OperationCanceledException) { _veSendQueue.Clear(); SetMessage("Envío cancelado.", "#fbbf24"); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException)
        {
            _veSendQueue.Clear();
            string detail = LinuxFileDiagnostics.Describe(ex);
            string friendly = detail.Contains("carpeta de recepción", StringComparison.OrdinalIgnoreCase)
                ? "Archivos NOVORA: el teléfono no tiene autorizada la carpeta de recepción. Ábrela en LINK Control → Archivos → Elegir carpeta NOVORA y reinicia VER PANTALLA."
                : "Archivos NOVORA: " + detail;
            SetMessage(friendly, "#f87171");
            runtime.ReportFilesRejected(friendly);
        }
        finally
        {
            _veSending = false;
            if (ownsCancel && ReferenceEquals(_veTransfer, stop)) _veTransfer = null;
            RefreshFunctionalVisionState();
        }
    }

    /// <summary>Wires the Integración "Archivos / Share" card: drop target and RECIBIR CARPETA NOVORA.</summary>
    private void ConfigureIntegrationExchangeVE(AvaloniaControl dropTarget, Button receiveFolder)
    {
        DragDrop.SetAllowDrop(dropTarget, true);
        dropTarget.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.Data.Contains(DataFormats.Files) || e.Data.Contains("text/uri-list")
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            e.Handled = true;
        });
        dropTarget.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            e.Handled = true;
            string[] paths = ExtractDropPathsVE(e.Data);
            if (paths.Length == 0) return;
            QueueVisionPathsVE(paths);
            if (paths.Length == 1 && _host.VisionRuntime?.Files.IsConnected == true) SetMessage("Archivo agregado a la transferencia.");
        });
        _veReceiveFolderButton = receiveFolder;
        receiveFolder.IsEnabled = !_veReceivingFolder;
        receiveFolder.Click += async (_, _) => await ReceiveNovoraFolderVEAsync();
        UpdateIntegrationSummaryVE();
    }

    private async Task ReceiveNovoraFolderVEAsync()
    {
        if (_veReceivingFolder) return;
        if (_host.SelectedTransport == "LAN")
        {
            SetMessage("ExchangeVE: " + LinuxNovoraFolder.LanMessage, "#fbbf24");
            return;
        }
        if (!_host.IsUsbAuthorized || _host.UsbSerial is not { } serial)
        {
            SetMessage("Conecta y autoriza un teléfono por USB antes de recibir archivos.", "#fbbf24");
            return;
        }
        _veReceivingFolder = true; SyncVisionExchangeVE();
        SetMessage("ExchangeVE: recibiendo /sdcard/NOVORA desde Android...");
        try
        {
            var result = await LinuxNovoraFolder.PullAsync(serial, _host.VisionSettings.ReceiveDirectory, CancellationToken.None);
            if (result.Success)
            {
                _veTransfers.RecordReceived(result.Files, result.Bytes, LinuxNovoraFolder.AndroidRoot);
                SetMessage($"ExchangeVE: carpeta NOVORA recibida en {result.Destination}.");
            }
            else SetMessage("ExchangeVE: " + result.Message, "#f87171");
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            SetMessage("ExchangeVE: " + ex.Message, "#f87171");
        }
        finally { _veReceivingFolder = false; SyncVisionExchangeVE(); }
    }

}
