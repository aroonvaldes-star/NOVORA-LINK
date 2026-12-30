using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Hardware.Display;
using Android.Media.Projection;
using Android.OS;
using Android.Views;
using NOVORA.Control;
using NOVORA.AndroidService;
using NOVORA.VisionEngine.Protocol;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using Resource = NOVORA.AndroidApp.Resource;

namespace NOVORA.AndroidVideo;

[Service(Name = "com.linkcontrol.novora.VideoService", Exported = false,
    ForegroundServiceType = ForegroundService.TypeMediaProjection | ForegroundService.TypeMicrophone)]
public sealed class NLAndroidVideoService : Service
{
    private const string ChannelId = "novora_video";
    private const int NotificationId = 215;
    private const string StopAction = "com.linkcontrol.novora.VIDEO_STOP";
    private const string ReconfigureAction = "com.linkcontrol.novora.VIDEO_RECONFIGURE";
    private const string OfferExtra = "novora.video.offer";
    private const string ResultExtra = "novora.video.result";
    private const string ProjectionExtra = "novora.video.projection";
    private static int _expectReconfiguration;
    private readonly SemaphoreSlim _stopGate = new(1, 1);
    private CancellationTokenSource? _lifetime;
    private Task _run = Task.CompletedTask;
    private MediaProjection? _projection;
    private NLAndroidProjectionCallback? _projectionCallback;
    private VirtualDisplay? _display;
    private NLAndroidVideoEncoder? _encoder;
    private NLAndroidVideoCompositor? _compositor;
    private NLControlCapturePolicySession? _capturePolicySession;
    private NLControlNetworkCapabilities? _captureCapabilities;
    private long _captureGeneration;
    private readonly NLControlCaptureTelemetrySequencer _captureTelemetrySequence = new();
    private TcpClient? _client;
    private TcpClient? _controlClient;
    private TcpClient? _audioClient;
    private TcpClient? _filesClient;
    private Task _controlTask = Task.CompletedTask;
    private NLAndroidAudioCapture? _audioCapture;
    private readonly Channel<bool> _displayChanges = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    private readonly Channel<NLControlVideoSourceOffer> _reconfigurations =
        Channel.CreateUnbounded<NLControlVideoSourceOffer>();

    public static void Start(Context context, Result result, Intent projectionData, NLControlVideoSourceOffer offer)
    {
        var intent = new Intent(context, typeof(NLAndroidVideoService));
        intent.PutExtra(OfferExtra, JsonSerializer.Serialize(offer));
        intent.PutExtra(ResultExtra, (int)result);
        intent.PutExtra(ProjectionExtra, projectionData);
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O) context.StartForegroundService(intent);
        else context.StartService(intent);
    }

    public static void Stop(Context context) =>
        context.StartService(new Intent(context, typeof(NLAndroidVideoService)).SetAction(StopAction));

    public static void ExpectReconfiguration() => Interlocked.Exchange(ref _expectReconfiguration, 1);

    public static void CancelExpectedReconfiguration() => Interlocked.Exchange(ref _expectReconfiguration, 0);

    public static void Reconfigure(Context context, NLControlVideoSourceOffer offer) =>
        context.StartService(new Intent(context, typeof(NLAndroidVideoService))
            .SetAction(ReconfigureAction)
            .PutExtra(OfferExtra, JsonSerializer.Serialize(offer)));

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnConfigurationChanged(Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        _displayChanges.Writer.TryWrite(true);
    }

    public override void OnCreate()
    {
        base.OnCreate();
        var manager = (NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Video de NOVORA", NotificationImportance.Low)
        { Description = "Captura visible de pantalla para VisionEngine", LockscreenVisibility = NotificationVisibility.Private });
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == StopAction)
        {
            Android.Util.Log.Warn("NOVORA-VE", "Motivo de parada: intent StopAction recibido.");
            CancelExpectedReconfiguration();
            StartService(new Intent(this, typeof(NLAndroidServiceControl)).SetAction(NLAndroidServiceControl.StopVideoAction));
            TryCancel(_lifetime);
            if (_run.IsCompleted)
                _ = StopVideoAsync();
            return StartCommandResult.NotSticky;
        }
        if (intent?.Action == ReconfigureAction)
        {
            string? updatedOffer = intent.GetStringExtra(OfferExtra);
            NLControlVideoSourceOffer? parsed = string.IsNullOrWhiteSpace(updatedOffer)
                ? null : JsonSerializer.Deserialize<NLControlVideoSourceOffer>(updatedOffer);
            if (parsed is not null && !_run.IsCompleted)
                _reconfigurations.Writer.TryWrite(parsed);
            return StartCommandResult.NotSticky;
        }
        string? offerJson = intent?.GetStringExtra(OfferExtra);
        var offer = string.IsNullOrWhiteSpace(offerJson)
            ? null : JsonSerializer.Deserialize<NLControlVideoSourceOffer>(offerJson);
        try
        {
            StartForegroundForOffer(offer);
        }
        catch (Java.Lang.SecurityException ex)
        {
            Android.Util.Log.Warn("NOVORA-VE", $"No se pudo iniciar el servicio en primer plano (token MediaProjection expirado o revocado): {ex.Message}");
            StopSelf(startId);
            return StartCommandResult.NotSticky;
        }
        if (!_run.IsCompleted) return StartCommandResult.NotSticky;
#pragma warning disable CS0618, CA1422
        var projectionData = intent?.GetParcelableExtra(ProjectionExtra) as Intent;
#pragma warning restore CS0618, CA1422
        int result = intent?.GetIntExtra(ResultExtra, (int)Result.Canceled) ?? (int)Result.Canceled;
        if (offer is null || projectionData is null || result != (int)Result.Ok)
        {
            StopSelf(startId);
            return StartCommandResult.NotSticky;
        }
        _lifetime = new CancellationTokenSource();
        _run = RunAsync((Result)result, projectionData, offer, _lifetime);
        return StartCommandResult.NotSticky;
    }

    private void StartForegroundForOffer(NLControlVideoSourceOffer? offer)
    {
        Notification notification = BuildNotification();
        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            ForegroundService serviceTypes = ForegroundService.TypeMediaProjection;
            if (offer is { AudioEnabled: true, AudioSource: NLControlAudioSource.Microphone } &&
                CheckSelfPermission(Android.Manifest.Permission.RecordAudio) == Permission.Granted)
            {
                serviceTypes |= ForegroundService.TypeMicrophone;
            }
            StartForeground(NotificationId, notification, serviceTypes);
            return;
        }
        StartForeground(NotificationId, notification);
    }

    private async Task RunAsync(Result result, Intent projectionData, NLControlVideoSourceOffer offer,
        CancellationTokenSource lifetime)
    {
        try
        {
            var projectionManager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
            _projection = projectionManager.GetMediaProjection((int)result, projectionData)
                ?? throw new InvalidOperationException("Android no entregó la captura de pantalla.");
            _projectionCallback = new NLAndroidProjectionCallback(() =>
            {
                Android.Util.Log.Warn("NOVORA-VE", "Motivo de parada: MediaProjection.OnStop (captura detenida por Android).");
                TryCancel(lifetime);
            });
            _projection.RegisterCallback(_projectionCallback, new Handler(Looper.MainLooper!));

            NLControlVideoSourceOffer nextOffer = offer;
            while (!lifetime.IsCancellationRequested)
            {
                try { await RunFeedAsync(nextOffer, lifetime.Token); }
                catch (System.OperationCanceledException) when (lifetime.IsCancellationRequested) { break; }
                catch (Exception ex) { Android.Util.Log.Warn("NOVORA-VE", ex.ToString()); }

                Android.Util.Log.Info("NOVORA-VE", "Motivo de parada: RunFeedAsync terminó; cancelación=" +
                    lifetime.IsCancellationRequested + ", reconfiguración=" + _expectReconfiguration + ".");
                if (lifetime.IsCancellationRequested) break;
                if (Interlocked.Exchange(ref _expectReconfiguration, 0) == 0) break;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(30));
                try { nextOffer = await _reconfigurations.Reader.ReadAsync(deadline.Token); }
                catch (System.OperationCanceledException) when (!lifetime.IsCancellationRequested) { break; }
            }
        }
        catch (System.OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Android.Util.Log.Error("NOVORA-VE", ex.ToString());
        }
        finally { await StopVideoAsync(); }
    }

    private async Task RunFeedAsync(NLControlVideoSourceOffer offer, CancellationToken lifetimeToken)
    {
        using var feed = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
        try
        {
            Validate(offer);
            _captureGeneration = offer.CaptureGeneration;
            _captureCapabilities = offer.CaptureCapabilities;
            // Same bounded kernel backlog as VE LAN; loopback autotuning would otherwise hide
            // video from the packet queue's age guard on the USB/ADB path.
            _client = new TcpClient
            {
                NoDelay = true,
                SendBufferSize = NLAndroidVideoLanClient.VideoSendBufferBytes(offer.Bitrate)
            };
            await _client.ConnectAsync("127.0.0.1", offer.Port, feed.Token);
            NetworkStream stream = _client.GetStream();
            await stream.WriteAsync(Convert.FromHexString(offer.Token), feed.Token);
            _controlClient = new TcpClient { NoDelay = true };
            await _controlClient.ConnectAsync("127.0.0.1", offer.ControlPort, feed.Token);
            NetworkStream controlStream = _controlClient.GetStream();
            await controlStream.WriteAsync(Convert.FromHexString(offer.ControlToken), feed.Token);
            _controlTask = RunControlAsync(controlStream, feed.Token);
            if (offer.FilesWireVersion == 2)
            {
                NLAndroidServiceFilesV2.MarkV2Negotiated(offer.CaptureGeneration);
                _filesClient = new TcpClient { NoDelay = true };
                await _filesClient.ConnectAsync("127.0.0.1", offer.FilesPort, feed.Token);
                NetworkStream filesStream = _filesClient.GetStream();
                await filesStream.WriteAsync(Convert.FromHexString(offer.FilesToken), feed.Token);
                await NLAndroidServiceFilesV2.AttachAsync(this, filesStream, offer.CaptureGeneration, feed.Token);
            }

            if (offer.AudioEnabled)
            {
                if (!OperatingSystem.IsAndroidVersionAtLeast(29))
                    throw new NotSupportedException("Audio LINK Control requiere Android 10 o posterior.");
                _audioClient = new TcpClient { NoDelay = true };
                await _audioClient.ConnectAsync("127.0.0.1", offer.AudioPort, feed.Token);
                NetworkStream audioStream = _audioClient.GetStream();
                await audioStream.WriteAsync(Convert.FromHexString(offer.AudioToken), feed.Token);
                bool microphone = offer.AudioSource == NLControlAudioSource.Microphone;
                // Tanto AudioPlaybackCapture (salida interna) como Micrófono requieren RECORD_AUDIO.
                // El PC espera este canal; si falta el permiso o Android rechaza la captura, el canal
                // queda conectado en silencio y VisionEngine continúa en modo solo video.
                if (CheckSelfPermission(Android.Manifest.Permission.RecordAudio) != Permission.Granted)
                    Android.Util.Log.Warn("NOVORA-AUDIO", "Audio USB sin permiso RECORD_AUDIO; VisionEngine continúa en solo video.");
                else
                {
                    try
                    {
                        _audioCapture = new NLAndroidAudioCapture(this, _projection, offer.MuteDeviceAudio, microphone);
                        await _audioCapture.StartAsync(audioStream, feed.Token);
                    }
                    catch (Exception ex) when (ex is Java.Lang.SecurityException or Java.Lang.UnsupportedOperationException or InvalidOperationException)
                    {
                        Android.Util.Log.Warn("NOVORA-AUDIO", $"Audio USB degradado a solo video: {ex.Message}");
                        if (_audioCapture is not null)
                        {
                            try { await _audioCapture.DisposeAsync(); } catch { }
                            _audioCapture = null;
                        }
                    }
                }
            }

            await RunVideoAsync(new VEProtocolWriter(stream), offer, _audioCapture?.Completion, feed.Token);
        }
        finally
        {
            feed.Cancel();
            Interlocked.Exchange(ref _capturePolicySession, null)?.Close();
            try { if (_display is not null) _display.Surface = null; } catch { }
            if (_compositor is not null) await _compositor.DisposeAsync();
            _compositor = null;
            if (_encoder is not null) await _encoder.DisposeAsync();
            _encoder = null;
            if (_audioCapture is not null && OperatingSystem.IsAndroidVersionAtLeast(29))
                await _audioCapture.DisposeAsync();
            _audioCapture = null;
            try { _client?.Dispose(); } catch { }
            _client = null;
            try { _controlClient?.Dispose(); } catch { }
            _controlClient = null;
            if (offer.FilesWireVersion == 2)
            {
                try { await NLAndroidServiceFilesV2.DetachAsync(offer.CaptureGeneration); } catch { }
                NLAndroidServiceFilesV2.ClearV2Negotiated(offer.CaptureGeneration);
            }
            try { _filesClient?.Dispose(); } catch { }
            _filesClient = null;
            try { _audioClient?.Dispose(); } catch { }
            _audioClient = null;
            try { await _controlTask.ConfigureAwait(false); }
            catch (Exception ex) when (ex is System.OperationCanceledException or IOException or ObjectDisposedException) { }
            _controlTask = Task.CompletedTask;
        }
    }

    private async Task RunVideoAsync(
        VEProtocolWriter writer,
        NLControlVideoSourceOffer offer,
        Task? audioCompletion,
        CancellationToken cancellationToken)
    {
        NLControlVideoSize encodedSize = GetCaptureSize(offer.MaxSize);
        NLControlVideoSize sourceSize = encodedSize;
        int baseRotation = GetDisplayRotationDegrees();
        int maxPacketLength = VEProtocolConstants.NegotiateMaxPacketLengthVE(
            encodedSize.Width,
            encodedSize.Height,
            offer.Bitrate,
            offer.Fps);
        await writer.WriteVideoSessionAsync(
            VEProtocolCodec.H264,
            new VEProtocolSession(
                encodedSize.Width,
                encodedSize.Height,
                false,
                0,
                maxPacketLength),
            cancellationToken);

        long nextPresentationTimeUs = 0;
        while (_displayChanges.Reader.TryRead(out _)) { }
        var encoderFailure = new TaskCompletionSource<Exception>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _encoder = new NLAndroidVideoEncoder(
            encodedSize.Width,
            encodedSize.Height,
            offer.Bitrate,
            offer.Fps,
            ex => encoderFailure.TrySetResult(ex), offer.CaptureGeneration,
            maxPacketLength, mobileData: offer.CaptureCapabilities?.MobileData == true);
        _compositor = new NLAndroidVideoCompositor(
            _encoder.InputSurface, encodedSize.Width, encodedSize.Height,
            offer.CaptureGeneration > 0 && offer.CaptureCapabilities?.CaptureFramePacing == true ? offer.Fps : 0);
        Surface captureSurface = await _compositor.GetCaptureSurfaceAsync(cancellationToken);
        await _compositor.UpdateSourceAsync(sourceSize.Width, sourceSize.Height, 0, cancellationToken);

        var metrics = Resources?.DisplayMetrics
            ?? throw new InvalidOperationException("Pantalla no disponible.");
        if (_display is null)
        {
            _display = _projection!.CreateVirtualDisplay(
                "NOVORA VisionEngine",
                sourceSize.Width,
                sourceSize.Height,
                (int)metrics.DensityDpi,
                (Android.Views.DisplayFlags)16,
                captureSurface,
                null,
                null)
                ?? throw new InvalidOperationException("Android no creó la pantalla virtual.");
        }
        else
        {
            _display.Resize(sourceSize.Width, sourceSize.Height, (int)metrics.DensityDpi);
            _display.Surface = captureSurface;
        }
        _encoder.Start();
        var activeEncoder = _encoder;
        var activeCompositor = _compositor;
        _capturePolicySession = new NLControlCapturePolicySession(offer.CaptureGeneration, offer.Bitrate,
            offer.Fps, offer.CaptureCapabilities ?? new(), activeEncoder.TrySetTargetBitrate,
            activeCompositor.TrySetTargetFps, mobileData: offer.CaptureCapabilities?.MobileData == true);

        // ChannelReader.ReadAllAsync devuelve un enumerador cuya liberación
        // asíncrona no está implementada en este runtime Android. Los recursos
        // reales pertenecen al encoder y se liberan en StopVideoAsync.
        IAsyncEnumerator<NLAndroidVideoPacket> packets =
            _encoder.Packets.ReadAllAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        Task<bool> packetReady = packets.MoveNextAsync().AsTask();
        Task<bool> displayChanged = _displayChanges.Reader
            .WaitToReadAsync(cancellationToken).AsTask();
        Task audioFailure = audioCompletion ?? Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        VEProtocolSession? pendingSession = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            Task completed = await Task.WhenAny(
                packetReady, displayChanged, encoderFailure.Task, audioFailure);
            if (completed == encoderFailure.Task)
                throw await encoderFailure.Task;
            if (completed == audioFailure)
            {
                await audioFailure;
                throw new EndOfStreamException("La captura de audio Android terminó inesperadamente.");
            }

            if (completed == displayChanged && await displayChanged)
            {
                while (_displayChanges.Reader.TryRead(out _)) { }
                displayChanged = _displayChanges.Reader.WaitToReadAsync(cancellationToken).AsTask();
                NLControlVideoSize next = GetCaptureSize(offer.MaxSize);
                int rotation = (GetDisplayRotationDegrees() - baseRotation + 360) % 360;
                sourceSize = next;
                await _compositor.UpdateSourceAsync(next.Width, next.Height, rotation, cancellationToken);
                metrics = Resources?.DisplayMetrics
                    ?? throw new InvalidOperationException("Pantalla no disponible.");
                _display.Resize(next.Width, next.Height, (int)metrics.DensityDpi);
                pendingSession = new VEProtocolSession(
                    encodedSize.Width,
                    encodedSize.Height,
                    true,
                    rotation,
                    maxPacketLength);
                _encoder.RequestKeyFrame();
                continue;
            }

            if (!await packetReady)
                throw new EndOfStreamException("El encoder Android cerró el video inesperadamente.");
            NLAndroidVideoPacket packet = packets.Current;
            try
            {
                activeEncoder.PacketDequeued(packet);
                if (pendingSession is not null)
                {
                    if (!packet.KeyFrame)
                    {
                        packetReady = packets.MoveNextAsync().AsTask();
                        continue;
                    }

                    await writer.WriteSessionUpdateAsync(pendingSession, cancellationToken);
                    pendingSession = null;
                }
                long? presentationTimeUs = packet.PresentationTimeUs;
                if (presentationTimeUs is long sourcePts)
                {
                    presentationTimeUs = Math.Max(nextPresentationTimeUs, sourcePts);
                    nextPresentationTimeUs = presentationTimeUs.Value + 1;
                }
                long writeStarted = TimeProvider.System.GetTimestamp();
                activeEncoder.Telemetry.BeginWrite();
                await writer.WriteVideoPacketAsync(
                    packet.Payload, presentationTimeUs, packet.Configuration, packet.KeyFrame,
                    cancellationToken);
                activeEncoder.Telemetry.RecordWrite(packet.Length, packet.Length + VEProtocolConstants.PacketHeaderSizeVE,
                    TimeProvider.System.GetElapsedTime(writeStarted));
                packetReady = packets.MoveNextAsync().AsTask();
            }
            finally
            {
                packet.Release();
            }
        }
    }

    private int GetDisplayRotationDegrees()
    {
        var manager = (DisplayManager?)GetSystemService(DisplayService);
        return manager?.GetDisplay(Android.Views.Display.DefaultDisplay)?.Rotation switch
        {
            SurfaceOrientation.Rotation90 => 90,
            SurfaceOrientation.Rotation180 => 180,
            SurfaceOrientation.Rotation270 => 270,
            _ => 0
        };
    }

    private NLControlVideoSize GetCaptureSize(int maxSize)
        => NLAndroidVideoEncoder.GetRealCaptureSize(this, maxSize);

    private static void Validate(NLControlVideoSourceOffer offer)
    {
        if (offer.Port is < 1 or > 65535 || offer.Token.Length != 64 ||
            offer.ControlPort is < 1 or > 65535 || offer.ControlToken.Length != 64 ||
            (offer.AudioEnabled &&
                (offer.AudioPort is < 1 or > 65535 || offer.AudioToken.Length != 64)) ||
            offer.Bitrate < NLControlMobileData.MinimumBitrate(offer.CaptureCapabilities?.MobileData == true) ||
            offer.Bitrate > 100_000_000 || offer.MaxSize is < 240 or > 4320 ||
            offer.Fps < NLControlMobileData.MinimumFps(offer.CaptureCapabilities?.MobileData == true) || offer.Fps > 120)
            throw new InvalidDataException("Oferta de video LINK Control inválida.");
        if (offer.FilesWireVersion is not (0 or 2) || offer.FilesWireVersion == 2 &&
            (offer.CaptureGeneration <= 0 || offer.FilesPort is < 1 or > 65535 || offer.FilesToken.Length != 64))
            throw new InvalidDataException("Oferta FILES USB inválida.");
        if (offer.FilesWireVersion == 2) _ = Convert.FromHexString(offer.FilesToken);
        _ = Convert.FromHexString(offer.Token);
        _ = Convert.FromHexString(offer.ControlToken);
        if (offer.AudioEnabled) _ = Convert.FromHexString(offer.AudioToken);
    }

    private async Task RunControlAsync(Stream stream, CancellationToken cancellationToken)
    {
        await NLControlInputLoop.RunDuplexAsync(
            stream,
            async (command, token) =>
            {
                if (command.Type == 17) { _encoder?.RequestKeyFrame(); return null; }
                if (command.Type == 23)
                {
                    NLControlCapturePolicy? policy = command.CapturePolicy;
                    var ack = policy is not null && _capturePolicySession is { } session
                        ? session.Apply(policy) : new NLControlCapturePolicyAck(
                            policy?.Generation ?? _captureGeneration, policy?.Sequence ?? 0, false,
                            policy?.TargetBitrate ?? 0, null, "La captura no está disponible.");
                    return new NLControlInputResponse(NLControlInputResponse.CapturePolicyAckType,
                        CapturePolicyAck: ack);
                }
                if (command.Type == 24 && _captureGeneration > 0 && _captureCapabilities?.StabilityTelemetry == true)
                    return new NLControlInputResponse(NLControlInputResponse.NetworkEchoType, Sequence: command.Sequence,
                        // CLOCK_MONOTONIC, the same base as the SurfaceTexture/MediaCodec timestamps.
                        DeviceClockUs: Java.Lang.JavaSystem.NanoTime() / 1000);
                return await NLAndroidControlAccessibilityService.ExecuteWithResponseAsync(command, token);
            },
            async (command, exception, token) =>
            {
                Android.Util.Log.Warn("NOVORA-VE",
                    $"Orden de control descartada sin detener VisionEngine: {exception.Message}");
                if (command.Type == 2)
                    await NLAndroidControlAccessibilityService.ResetPointersAsync(token);
            },
            TimeSpan.FromSeconds(2),
            cancellationToken, _captureGeneration > 0 && _captureCapabilities?.StabilityTelemetry == true
                ? CaptureTelemetryResponse : null);
    }

    private NLControlInputResponse? CaptureTelemetryResponse()
    {
        NLControlCaptureTelemetry? sample = _encoder?.TakeTelemetry();
        return sample is null ? null : new(NLControlInputResponse.CaptureTelemetryType,
            CaptureTelemetry: _captureTelemetrySequence.Stamp(sample));
    }

    private Notification BuildNotification()
    {
        var stop = new Intent(this, typeof(NLAndroidVideoService)).SetAction(StopAction);
        var pending = PendingIntent.GetService(this, 215, stop, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        return new Notification.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Drawable.novora_notification)
            .SetContentTitle("VisionEngine · pantalla USB")
            .SetContentText("Compartiendo la pantalla con la PC por USB")
            .SetStyle(new Notification.BigTextStyle().BigText("Compartiendo la pantalla con la PC por USB"))
            .SetVisibility(NotificationVisibility.Public)
            .SetOnlyAlertOnce(true).SetShowWhen(false)
            .SetOngoing(true)
            .AddAction(new Notification.Action.Builder(null, "Detener", pending).Build())
            .Build();
    }

    private async Task StopVideoAsync()
    {
        await _stopGate.WaitAsync().ConfigureAwait(false);
        try
        {
            CancelExpectedReconfiguration();
            var lifetime = Interlocked.Exchange(ref _lifetime, null);
            TryCancel(lifetime);
            Interlocked.Exchange(ref _capturePolicySession, null)?.Close();
            try { _display?.Release(); } catch { }
            _display = null;
            if (_compositor is not null) await _compositor.DisposeAsync();
            _compositor = null;
            if (_projection is not null && _projectionCallback is not null)
            {
                try { _projection.UnregisterCallback(_projectionCallback); } catch { }
            }
            _projectionCallback = null;
            try { _projection?.Stop(); } catch { }
            _projection = null;
            if (_encoder is not null) await _encoder.DisposeAsync();
            _encoder = null;
            if (_audioCapture is not null && OperatingSystem.IsAndroidVersionAtLeast(29))
                await _audioCapture.DisposeAsync();
            _audioCapture = null;
            try { _client?.Dispose(); } catch { }
            _client = null;
            try { _controlClient?.Dispose(); } catch { }
            _controlClient = null;
            try { _filesClient?.Dispose(); } catch { }
            _filesClient = null;
            try { _audioClient?.Dispose(); } catch { }
            _audioClient = null;
            try { await _controlTask.ConfigureAwait(false); }
            catch (Exception ex) when (ex is System.OperationCanceledException or IOException or ObjectDisposedException) { }
            _controlTask = Task.CompletedTask;
            lifetime?.Dispose();
            StopForeground(StopForegroundFlags.Remove);
            StopSelf();
        }
        finally
        {
            _stopGate.Release();
        }
    }

    public override void OnDestroy()
    {
        TryCancel(_lifetime);
        base.OnDestroy();
    }

    private static void TryCancel(CancellationTokenSource? source)
    {
        if (source is null) return;
        try { source.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private sealed class NLAndroidProjectionCallback(Action stopped) : MediaProjection.Callback
    {
        public override void OnStop() => stopped();
    }
}
