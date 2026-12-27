using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using NOVORA.Control;
using Resource = NOVORA.AndroidApp.Resource;
using Uri = Android.Net.Uri;

namespace NOVORA.AndroidService;

public sealed partial class NLAndroidServiceControl
{
    private const string FilesChannelId = "novora_files_transfer";
    private const int FilesNotificationId = 218;
    private CancellationTokenSource? _backgroundTransferStop;
    private long _lastFilesNotifyTick;
    private int _lastFilesNotifyPercent = -1;

    public string FileTransferMessage { get; private set; } = "";
    public int FileProgressPercent { get; private set; }
    public int TotalProgressPercent { get; private set; }
    public string CurrentTransferFileName { get; private set; } = "";
    public int FileTransferCompleted { get; private set; }
    public int FileTransferTotal { get; private set; }

    private void StartBackgroundFileTransfer(Intent intent)
    {
        var clip = intent.ClipData;
        if (clip is null || clip.ItemCount is < 1 or > 100 || !BeginFileTransfer()) return;
        var uris = new List<Uri>(clip.ItemCount);
        for (int i = 0; i < clip.ItemCount; i++)
        {
            Uri? uri = clip.GetItemAt(i)?.Uri;
            if (uri?.Scheme != "content") { EndFileTransfer(); return; }
            uris.Add(uri);
        }
        var stop = new CancellationTokenSource();
        _backgroundTransferStop = stop;
        long generation = Session.Current.Generation;
        FileProgressPercent = 0;
        TotalProgressPercent = 0;
        FileTransferCompleted = 0;
        FileTransferTotal = uris.Count;
        CurrentTransferFileName = "";
        _lastFilesNotifyTick = 0;
        _lastFilesNotifyPercent = -1;
        SetFileTransferMessage($"Enviando 0/{uris.Count} archivos en segundo plano.");
        PublishFilesNotification($"Enviando 0/{uris.Count} archivos", FileTransferMessage, 0, ongoing: true, force: true);
        _ = RunBackgroundFileTransferAsync(uris, generation, stop);
    }

    public void CancelBackgroundFileTransfer() => _backgroundTransferStop?.Cancel();

    private async Task RunBackgroundFileTransferAsync(IReadOnlyList<Uri> uris, long generation,
        CancellationTokenSource stop)
    {
        int completed = 0;
        long completedBytes = 0;
        long totalBytes = 0;
        void TransferState(object? sender, string message) => SetFileTransferMessage(message);
        FileTransferStateChanged += TransferState;
        try
        {
            var items = new List<(Uri Uri, string Name, long Length)>(uris.Count);
            foreach (Uri uri in uris)
            {
                var (name, length) = DescribeTransferUri(uri);
                items.Add((uri, name, length));
                totalBytes += Math.Max(0, length);
            }
            if (totalBytes <= 0) totalBytes = Math.Max(1, items.Count);

            foreach (var (uri, name, length) in items)
            {
                stop.Token.ThrowIfCancellationRequested();
                if (Session.Current.Generation != generation || Session.Current.Phase != NLControlSessionPhase.Connected)
                    throw new IOException("La conexión cambió durante el envío.");

                CurrentTransferFileName = name;
                FileProgressPercent = 0;
                FileTransferCompleted = completed;
                using var stream = ContentResolver!.OpenInputStream(uri)
                    ?? throw new IOException("No se pudo abrir " + name + ".");

                string startText = $"{completed + 1}/{items.Count}: {name} · 0% (Total {TotalProgressPercent}%)";
                SetFileTransferMessage(startText);
                PublishFilesNotification(
                    $"Enviando {completed + 1}/{items.Count} · {FileProgressPercent}%",
                    $"{name} · Total {TotalProgressPercent}%",
                    TotalProgressPercent, ongoing: true, force: true);

                long fileTarget = Math.Max(1, length);
                await SendFileToPcAsync(stream, name, length,
                    new Progress<long>(bytes =>
                    {
                        int filePct = length <= 0 ? 100 : (int)Math.Clamp(bytes * 100.0 / fileTarget, 0, 100);
                        int totalPct = (int)Math.Clamp((completedBytes + Math.Min(bytes, length)) * 100.0 / totalBytes, 0, 100);
                        FileProgressPercent = filePct;
                        TotalProgressPercent = totalPct;
                        string msg = $"{completed + 1}/{items.Count}: {name} · {filePct}% · Total {totalPct}%";
                        SetFileTransferMessage(msg);
                        PublishFilesNotification(
                            $"Enviando {completed + 1}/{items.Count} · Archivo {filePct}%",
                            $"{name} · Total {totalPct}%",
                            totalPct, ongoing: true, force: false);
                    }),
                    stop.Token);

                completed++;
                completedBytes += Math.Max(0, length);
                FileTransferCompleted = completed;
                FileProgressPercent = 100;
                TotalProgressPercent = (int)Math.Clamp(completedBytes * 100.0 / totalBytes, 0, 100);
                SetFileTransferMessage($"{completed}/{items.Count}: {name} recibido y verificado en PC ({TotalProgressPercent}%).");
                PublishFilesNotification(
                    $"Enviando {completed}/{items.Count} · Total {TotalProgressPercent}%",
                    $"{name} completado",
                    TotalProgressPercent, ongoing: completed < items.Count, force: true);
            }

            FileProgressPercent = 100;
            TotalProgressPercent = 100;
            string doneMsg = $"Envío completo: {completed} archivo(s) verificado(s) en PC.";
            SetFileTransferMessage(doneMsg);
            PublishFilesNotification("Envío completo (100%)", doneMsg, 100, ongoing: false, force: true);
        }
        catch (System.OperationCanceledException)
        {
            string cancelMsg = $"Envío cancelado. {completed} archivo(s) completado(s).";
            SetFileTransferMessage(cancelMsg);
            PublishFilesNotification("Envío cancelado", cancelMsg, TotalProgressPercent, ongoing: false, force: true);
        }
        catch (Exception ex)
        {
            string errMsg = $"Envío interrumpido tras {completed} archivo(s): {ex.Message}";
            SetFileTransferMessage(errMsg);
            PublishFilesNotification("Error en envío", errMsg, TotalProgressPercent, ongoing: false, force: true);
        }
        finally
        {
            FileTransferStateChanged -= TransferState;
            if (ReferenceEquals(_backgroundTransferStop, stop)) _backgroundTransferStop = null;
            EndFileTransfer();
            stop.Dispose();
        }
    }

    private void PublishFilesNotification(string title, string detail, int totalPercent, bool ongoing, bool force)
    {
        if (_destroyed || !NotificationsAllowed()) return;
        long now = System.Environment.TickCount64;
        if (!force && totalPercent == _lastFilesNotifyPercent && now - _lastFilesNotifyTick < 250)
            return;
        _lastFilesNotifyTick = now;
        _lastFilesNotifyPercent = totalPercent;

        Post(() =>
        {
            if (_destroyed) return;
            var manager = (NotificationManager?)GetSystemService(NotificationService);
            if (manager is null) return;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                manager.CreateNotificationChannel(new NotificationChannel(
                    FilesChannelId, "Transferencia de archivos", NotificationImportance.Low)
                {
                    Description = "Progreso de archivos enviados a NOVORA PC en segundo plano",
                    LockscreenVisibility = NotificationVisibility.Public
                });
            }

            var open = PendingIntent.GetActivity(this, 218,
                new Intent(this, typeof(NOVORA.AndroidUI.NLAndroidUIShareActivity)).AddFlags(ActivityFlags.SingleTop),
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
            var builder = new Notification.Builder(this, FilesChannelId)
                .SetSmallIcon(Resource.Drawable.novora_notification)
                .SetContentTitle(title)
                .SetContentText(detail)
                .SetContentIntent(open)
                .SetOnlyAlertOnce(true)
                .SetOngoing(ongoing)
                .SetAutoCancel(!ongoing);
            if (ongoing)
            {
                builder.SetProgress(100, Math.Clamp(totalPercent, 0, 100), false);
                var cancelIntent = new Intent(this, typeof(NLAndroidServiceControl)).SetAction(CancelFilesAction);
                var cancelPending = PendingIntent.GetService(this, 219, cancelIntent,
                    PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
                builder.AddAction(new Notification.Action.Builder(null, "Cancelar", cancelPending).Build());
            }
            else
            {
                builder.SetProgress(0, 0, false);
            }
            manager.Notify(FilesNotificationId, builder.Build());
        });
    }

    private (string Name, long Length) DescribeTransferUri(Uri uri)
    {
        using var cursor = ContentResolver!.Query(uri,
            new[] { IOpenableColumns.DisplayName, IOpenableColumns.Size }, null, null, null);
        if (cursor?.MoveToFirst() != true || cursor.IsNull(0) || cursor.IsNull(1))
            throw new IOException("El proveedor no informa el nombre y tamaño. Guarda una copia local y vuelve a elegirla.");
        string name = NLControlFileStorage.SafeName(cursor.GetString(0)!);
        long length = cursor.GetLong(1);
        if (length is < 0 or > NLControlFileReceiver.MaxLength)
            throw new IOException("El archivo supera el límite de 2 GiB: " + name);
        return (name, length);
    }

    private void SetFileTransferMessage(string message)
    {
        FileTransferMessage = message;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
