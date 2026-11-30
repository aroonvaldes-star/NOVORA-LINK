using NOVORA.Service;
using NOVORA.VisionEngine.Video;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;

namespace NOVORA.VisionEngine.Renderer;

/// <summary>
/// Renderer de baja latencia de VisionEngine.
///
/// Principios:
/// - Cola pequeña.
/// - Siempre presentar el frame más reciente.
/// - Nunca bloquear el decoder esperando a la UI.
/// - No publicar telemetría por frame.
/// - Estado sólo cuando cambia.
/// - Métricas limitadas a una frecuencia baja y estable.
/// </summary>
public sealed class VERendererManager : IAsyncDisposable
{
    public const int CapacityVE = 2;

    /*
     * 250 ms = 4 publicaciones de métricas por segundo.
     *
     * El renderer puede trabajar a 60/90/120 FPS sin generar
     * decenas o cientos de eventos UI por segundo.
     */
    private const long MetricsPublishIntervalMsVE = 250;

    private readonly NLServiceNovoraPaths _pathsVE;
    private readonly VERendererQueue<VEVideoFrame> _queueVE =
        new(CapacityVE);

    private readonly object _gateVE =
        new();

    private readonly VERendererPresentationTiming _presentationTimingVE =
        new(Stopwatch.Frequency);
    private DispatcherTimer? _presentationWatchdogVE;
    private bool _hasPresentationSampleVE;
    private long _lastPresentationTimestampVE;
    private long _lastStallLogTickVE;
    private long _presentationWindowTimestampVE;
    private long _presentationWindowFramesVE;
    private double _presentedFpsVE;
    private double _lastPresentIntervalMsVE;
    private double _presentationJitterMsVE;
    private long _compositionFallbacksVE;

    private VERendererStatus _statusVE =
        VERendererStatus.CreateInitialVE();

    private VERendererSurface? _surfaceVE;
    private VERendererDevice? _deviceVE;
    private VERendererFrame? _frameRendererVE;

    private bool _startedVE;
    private bool _renderPendingVE;
    private bool _compositionHookedVE;
    private int _privacyProtectedVE;
    private bool _disposedVE;

    private int _rotationDegreesVE;

    private long _framesQueuedVE;
    private long _framesPresentedVE;
    private long _framesDroppedVE;
    private long _renderErrorsVE;

    private double _lastFrameAgeMsVE;
    private double _lastRenderLatencyMsVE;
    private double _lastReceiveToPresentMsVE;
    private long _lastPresentedSourcePtsUsVE;
    private long _lastPresentedAtTimestampVE;

    /*
     * TickCount64 evita crear DateTime sólo para saber
     * cuándo volver a publicar telemetría.
     */
    private long _lastMetricsPublishTickVE;

    /*
     * Cacheamos datos visuales del último frame para no reconstruir
     * VERendererStatus en cada presentación.
     */
    private int _lastWidthVE;
    private int _lastHeightVE;
    private string? _lastPixelFormatVE;
    private string? _lastBackendVE;

    public VERendererManager(
        NLServiceNovoraPaths paths)
    {
        _pathsVE =
            paths ??
            throw new ArgumentNullException(
                nameof(paths));
    }

    public event EventHandler<VERendererStatus>?
        StatusChangedVE;

    public VERendererStatus StatusVE
    {
        get
        {
            lock (_gateVE)
            {
                return _statusVE;
            }
        }
    }

    public int RotationDegreesVE
    {
        get =>
            Volatile.Read(
                ref _rotationDegreesVE);

        set =>
            Volatile.Write(
                ref _rotationDegreesVE,
                VERendererRotation.NormalizeVE(
                    value));
    }

    public bool IsPrivacyProtectedVE =>
        Volatile.Read(ref _privacyProtectedVE) != 0;

    public void ConfigurePresentationTimingVE(bool enabled, double refreshRateHz)
    {
        ThrowIfDisposedVE();
        _presentationTimingVE.ConfigureVE(enabled, refreshRateHz, Stopwatch.GetTimestamp());
        ResetPresentationStatisticsVE();

        VERendererSurface? surface = GetSurfaceVE();
        if (surface is null)
            return;

        void ApplyOnUiVE()
        {
            if (_disposedVE || !ReferenceEquals(surface, GetSurfaceVE()))
                return;
            UpdatePresentationWatchdogOnUiVE();
            if (_startedVE && !IsPrivacyProtectedVE && _queueVE.CountVE > 0)
                ScheduleRenderVE();
        }

        if (surface.Dispatcher.CheckAccess())
            ApplyOnUiVE();
        else
            _ = surface.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(ApplyOnUiVE));
    }

    public void SetPrivacyProtectedVE(bool protectedVE)
    {
        ThrowIfDisposedVE();

        int next = protectedVE ? 1 : 0;
        int previous = Interlocked.Exchange(ref _privacyProtectedVE, next);
        if (previous == next)
            return;

        if (!protectedVE)
        {
            VERendererSurface? resumeSurface = GetSurfaceVE();
            if (resumeSurface is not null)
                _ = resumeSurface.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() =>
                {
                    if (_disposedVE || !ReferenceEquals(resumeSurface, GetSurfaceVE()))
                        return;
                    _presentationTimingVE.ResetVE(Stopwatch.GetTimestamp());
                    ResetPresentationStatisticsVE();
                    UpdatePresentationWatchdogOnUiVE();
                    if (_startedVE && !IsPrivacyProtectedVE && _queueVE.CountVE > 0)
                        ScheduleRenderVE();
                }));
            return;
        }

        int dropped = _queueVE.DrainVE();
        Interlocked.Add(ref _framesDroppedVE, dropped);

        VERendererSurface? surface = GetSurfaceVE();
        if (surface is null)
            return;

        _ = surface.Dispatcher.BeginInvoke(
            DispatcherPriority.Send,
            new Action(ClearPrivacySurfaceOnUiVE));
    }

    public int DrainPendingFramesVE()
    {
        if (_disposedVE)
            return 0;

        int dropped = _queueVE.DrainVE();
        if (dropped > 0)
            Interlocked.Add(ref _framesDroppedVE, dropped);
        return dropped;
    }

    // ============================================================
    // HOST
    // ============================================================

    public void AttachHostVE(
        VERendererHost host)
    {
        ThrowIfDisposedVE();

        ArgumentNullException.ThrowIfNull(
            host);

        VERendererSurface surface =
            VERendererSurface.FromHostVE(
                host);

        VERendererSurface? previous;

        lock (_gateVE)
        {
            previous =
                _surfaceVE;

            _surfaceVE =
                surface;
        }

        if (
            previous is not null &&
            previous.Handle != surface.Handle)
        {
            ReleaseNativeVE(
                previous.Dispatcher);
        }

        PublishStatusVE(
            StatusVE with
            {
                HostAttached = true,
                State =
                    _startedVE
                        ? VERendererStates.Starting
                        : VERendererStates.Stopped,
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    _startedVE
                        ? "Host de video conectado; preparando Direct3D11."
                        : "Host de video VisionEngine conectado.",
                LastError = null
            });

        if (_startedVE)
        {
            ScheduleRenderVE();
        }
    }

    public void DetachHostVE()
    {
        VERendererSurface? surface;

        lock (_gateVE)
        {
            surface =
                _surfaceVE;

            _surfaceVE =
                null;
        }

        if (surface is not null)
        {
            ReleaseNativeVE(
                surface.Dispatcher);
        }

        int dropped =
            _queueVE.DrainVE();

        Interlocked.Add(
            ref _framesDroppedVE,
            dropped);

        PublishStatusVE(
            StatusVE with
            {
                State =
                    _startedVE
                        ? VERendererStates.WaitingForHost
                        : VERendererStates.Stopped,
                HostAttached = false,
                RendererEnabled = false,
                Backend = null,
                TextureWidth = 0,
                TextureHeight = 0,
                PixelFormat = null,
                Metrics =
                    VEMetricsSnapshot(),
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    _startedVE
                        ? "VisionEngine espera un VERendererHost."
                        : "Host de video VisionEngine desconectado.",
                LastError = null
            });
    }

    // ============================================================
    // START
    // ============================================================

    public async Task StartAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposedVE();

        cancellationToken
            .ThrowIfCancellationRequested();

        _startedVE =
            true;

        _presentationTimingVE.ResetVE(Stopwatch.GetTimestamp());
        ResetPresentationStatisticsVE();
        Interlocked.Exchange(ref _compositionFallbacksVE, 0);

        _lastMetricsPublishTickVE =
            Environment.TickCount64;

        VERendererSurface? surface =
            GetSurfaceVE();

        if (surface is null)
        {
            PublishStatusVE(
                StatusVE with
                {
                    State =
                        VERendererStates.WaitingForHost,
                    HostAttached = false,
                    RendererEnabled = false,
                    UpdatedAtUtc =
                        DateTimeOffset.UtcNow,
                    Message =
                        "Renderer listo; agrega VERendererHost a tu XAML para presentar video.",
                    LastError = null
                });

            return;
        }

        PublishStatusVE(
            StatusVE with
            {
                State =
                    VERendererStates.Starting,
                HostAttached = true,
                RendererEnabled = false,
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    "Inicializando SDL3/Direct3D11.",
                LastError = null
            });

        await surface
            .Dispatcher
            .InvokeAsync(
                () =>
                    EnsureNativeOnUiVE(
                        surface),
                DispatcherPriority.Render,
                cancellationToken);
    }

    // ============================================================
    // FRAME INPUT
    // ============================================================

    public void QueueFrameVE(
        VEVideoFrame frame)
    {
        ThrowIfDisposedVE();

        ArgumentNullException.ThrowIfNull(
            frame);

        if (!_startedVE)
        {
            frame.Dispose();

            Interlocked.Increment(
                ref _framesDroppedVE);

            return;
        }

        if (IsPrivacyProtectedVE)
        {
            frame.Dispose();
            Interlocked.Increment(ref _framesDroppedVE);
            PublishMetricsIfDueVE();
            return;
        }

        VERendererSurface? surface =
            GetSurfaceVE();

        if (surface is null)
        {
            frame.Dispose();

            Interlocked.Increment(
                ref _framesDroppedVE);

            /*
             * No disparamos evento por cada frame perdido.
             * La telemetría queda rate-limited.
             */
            PublishMetricsIfDueVE();

            return;
        }

        int dropped =
            _queueVE.EnqueueVE(
                frame);

        Interlocked.Increment(
            ref _framesQueuedVE);

        if (dropped > 0)
        {
            Interlocked.Add(
                ref _framesDroppedVE,
                dropped);
        }

        /*
         * No PublishStatus por frame.
         */
        PublishMetricsIfDueVE();

        ScheduleRenderVE();
    }

    // ============================================================
    // SCHEDULER
    // ============================================================

    private void ScheduleRenderVE()
    {
        VERendererSurface? surface =
            GetSurfaceVE();

        if (
            surface is null ||
            !_startedVE || IsPrivacyProtectedVE ||
            !_presentationTimingVE.ShouldPresentOnArrivalVE(Stopwatch.GetTimestamp()))
        {
            return;
        }

        lock (_gateVE)
        {
            if (_renderPendingVE)
            {
                return;
            }

            _renderPendingVE =
                true;
        }

        _ =
            surface
                .Dispatcher
                .BeginInvoke(
                    DispatcherPriority.Render,
                    new Action(
                        () => ProcessLatestOnUiVE()));
    }

    // ============================================================
    // UI PRESENTATION
    // ============================================================

    private void ProcessLatestOnUiVE(bool compositionDrivenVE = false)
    {
        lock (_gateVE)
        {
            _renderPendingVE =
                false;
        }

        if (!_startedVE)
        {
            return;
        }

        VERendererSurface? surface =
            GetSurfaceVE();

        if (surface is null)
        {
            return;
        }

        // Un callback encolado antes de un tick o cambio de modo no debe
        // presentar de nuevo durante el mismo periodo de composición.
        if (!compositionDrivenVE &&
            !_presentationTimingVE.ShouldPresentOnArrivalVE(Stopwatch.GetTimestamp()))
            return;

        try
        {
            EnsureNativeOnUiVE(
                surface);

            _deviceVE?.PumpEventsVE();

            if (IsPrivacyProtectedVE)
            {
                int privacyDropped = _queueVE.DrainVE();
                Interlocked.Add(ref _framesDroppedVE, privacyDropped);
                _deviceVE?.ClearVE();
                PublishMetricsIfDueVE();
                return;
            }

            if (
                !_queueVE.TryTakeLatestVE(
                    out VEVideoFrame? frame,
                    out int stale) ||
                frame is null)
            {
                return;
            }

            if (stale > 0)
            {
                Interlocked.Add(
                    ref _framesDroppedVE,
                    stale);
            }

            using (frame)
            {
                int rotation =
                    Volatile.Read(
                        ref _rotationDegreesVE);

                long presentationStartedAt = Stopwatch.GetTimestamp();
                var result =
                    _frameRendererVE!
                        .PresentVE(
                            frame,
                            rotation);

                Interlocked.Increment(
                    ref _framesPresentedVE);

                if (_presentationTimingVE.EnabledVE && !compositionDrivenVE &&
                    _hasPresentationSampleVE)
                    Interlocked.Increment(ref _compositionFallbacksVE);
                long presentedAt = Stopwatch.GetTimestamp();
                _presentationTimingVE.RecordPresentationVE(presentationStartedAt, compositionDrivenVE);
                RecordPresentationStatisticsVE(presentedAt);

                _lastRenderLatencyMsVE =
                    result.RenderLatencyMs;

                _lastFrameAgeMsVE =
                    Math.Max(
                        0,
                        (
                            DateTimeOffset.UtcNow -
                            frame.DecodedAtUtc
                        ).TotalMilliseconds);

                if (frame.ReceivedTimestamp > 0)
                    _lastReceiveToPresentMsVE =
                        Stopwatch.GetElapsedTime(frame.ReceivedTimestamp, presentedAt).TotalMilliseconds;
                if (frame.SourcePresentationTimeUs is long sourcePts)
                {
                    Volatile.Write(ref _lastPresentedSourcePtsUsVE, sourcePts);
                    Volatile.Write(ref _lastPresentedAtTimestampVE, presentedAt);
                }

                /*
                 * Guardamos atributos.
                 * No construimos un Status completo cada frame.
                 */
                _lastWidthVE =
                    result.Width;

                _lastHeightVE =
                    result.Height;

                _lastPixelFormatVE =
                    result.Format.ToString();

                _lastBackendVE =
                    _deviceVE?
                        .BackendVE;

                PublishMetricsIfDueVE();
            }
        }
        catch (Exception ex)
        {
            Interlocked.Increment(
                ref _renderErrorsVE);

            PublishStatusVE(
                StatusVE with
                {
                    State =
                        VERendererStates.Failed,
                    RendererEnabled = false,
                    Metrics =
                        VEMetricsSnapshot(),
                    UpdatedAtUtc =
                        DateTimeOffset.UtcNow,
                    Message =
                        "Falló la presentación de video VisionEngine.",
                    LastError =
                        ex.Message
                });

            return;
        }

        /*
         * Si mientras renderizábamos llegó un frame nuevo,
         * agendamos otra presentación.
         */
        if (_queueVE.CountVE > 0)
        {
            ScheduleRenderVE();
        }
    }

    // ============================================================
    // NATIVE
    // ============================================================

    private void EnsureNativeOnUiVE(
        VERendererSurface surface)
    {
        if (
            _deviceVE?.IsOpenVE == true &&
            _frameRendererVE is not null)
        {
            return;
        }

        _frameRendererVE?
            .Dispose();

        _deviceVE?
            .Dispose();

        VERendererDevice device =
            new(_pathsVE);

        try
        {
            device.OpenVE(
                surface.Handle);

            _deviceVE =
                device;

            _frameRendererVE =
                new VERendererFrame(
                    device);
        }
        catch
        {
            device.Dispose();

            throw;
        }

        _lastBackendVE =
            _deviceVE.BackendVE;

        HookCompositionEventsVE();

        if (IsPrivacyProtectedVE)
            _deviceVE.ClearVE();

        PublishStatusVE(
            StatusVE with
            {
                State =
                    VERendererStates.Running,
                HostAttached = true,
                RendererEnabled = true,
                Backend =
                    _deviceVE.BackendVE,
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    $"Renderer VisionEngine activo por {_deviceVE.BackendVE}.",
                LastError = null
            });
    }

    private void HookCompositionEventsVE()
    {
        if (_compositionHookedVE)
            return;

        CompositionTarget.Rendering += CompositionTarget_RenderingVE;
        _compositionHookedVE = true;
        UpdatePresentationWatchdogOnUiVE();
    }

    private void UnhookCompositionEventsVE()
    {
        StopPresentationWatchdogOnUiVE();
        _presentationTimingVE.ResetVE(Stopwatch.GetTimestamp());
        if (!_compositionHookedVE)
            return;

        CompositionTarget.Rendering -= CompositionTarget_RenderingVE;
        _compositionHookedVE = false;
    }

    private void CompositionTarget_RenderingVE(object? sender, EventArgs e)
    {
        try
        {
            _deviceVE?.PumpEventsVE();
            if (_startedVE && !IsPrivacyProtectedVE &&
                e is RenderingEventArgs rendering &&
                _presentationTimingVE.ShouldPresentOnCompositionVE(
                    rendering.RenderingTime.Ticks, Stopwatch.GetTimestamp()) &&
                _queueVE.CountVE > 0)
                ProcessLatestOnUiVE(compositionDrivenVE: true);
        }
        catch
        {
            // El bombeo SDL de eventos no debe derribar la presentación.
        }
    }

    private void UpdatePresentationWatchdogOnUiVE()
    {
        if (!_startedVE || !_compositionHookedVE || IsPrivacyProtectedVE ||
            !_presentationTimingVE.EnabledVE)
        {
            StopPresentationWatchdogOnUiVE();
            return;
        }

        if (_presentationWatchdogVE is null)
        {
            _presentationWatchdogVE = new DispatcherTimer(
                DispatcherPriority.Render, Dispatcher.CurrentDispatcher);
            _presentationWatchdogVE.Tick += PresentationWatchdog_TickVE;
        }
        _presentationWatchdogVE.Interval = TimeSpan.FromMilliseconds(
            Math.Clamp(1000d / _presentationTimingVE.RefreshRateHzVE, 4d, 50d));
        _presentationWatchdogVE.Start();
    }

    private void StopPresentationWatchdogOnUiVE()
    {
        if (_presentationWatchdogVE is null)
            return;
        _presentationWatchdogVE.Stop();
        _presentationWatchdogVE.Tick -= PresentationWatchdog_TickVE;
        _presentationWatchdogVE = null;
    }

    private void PresentationWatchdog_TickVE(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _presentationWatchdogVE))
            return;
        if (!_startedVE || IsPrivacyProtectedVE || !_presentationTimingVE.EnabledVE)
        {
            if (_startedVE && !IsPrivacyProtectedVE)
                WriteStallLogVE("watchdog detenido sin privacidad: timing deshabilitado");
            StopPresentationWatchdogOnUiVE();
            return;
        }
        if (_queueVE.CountVE > 0 &&
            _presentationTimingVE.ShouldPresentOnArrivalVE(Stopwatch.GetTimestamp()))
            ProcessLatestOnUiVE();
        DiagnosePresentationStallVE();
        PublishMetricsIfDueVE();
    }

    // Diagnóstico: separa un stream que dejó de llegar (cola vacía) de un render que no presenta (cola con fotogramas).
    private void DiagnosePresentationStallVE()
    {
        long now = Stopwatch.GetTimestamp();
        long last = _lastPresentationTimestampVE;
        if (last == 0 || Stopwatch.GetElapsedTime(last, now).TotalMilliseconds < 2000)
            return;

        long tick = Environment.TickCount64;
        if (tick - _lastStallLogTickVE < 5000)
            return;
        _lastStallLogTickVE = tick;

        long composition = _presentationTimingVE.LastCompositionTimestampVE;
        string sinceComposition = composition == 0
            ? "sin composicion"
            : $"{Stopwatch.GetElapsedTime(composition, now).TotalMilliseconds:F0} ms";
        WriteStallLogVE(
            $"sin presentar {Stopwatch.GetElapsedTime(last, now).TotalMilliseconds:F0} ms; " +
            $"cola={_queueVE.CountVE}; composicion={sinceComposition}; " +
            $"hook={_compositionHookedVE}; watchdog={_presentationWatchdogVE is not null}; " +
            $"privacidad={IsPrivacyProtectedVE}");
    }

    private static void WriteStallLogVE(string line)
    {
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "NOVORA_VE_stall.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 1_048_576)
                File.Move(path, path + ".old", overwrite: true);
            File.AppendAllText(path, $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    private void ResetPresentationStatisticsVE()
    {
        lock (_gateVE)
        {
            _hasPresentationSampleVE = false;
            _lastPresentationTimestampVE = 0;
            _presentationWindowTimestampVE = Stopwatch.GetTimestamp();
            _presentationWindowFramesVE = 0;
            _presentedFpsVE = 0;
            _lastPresentIntervalMsVE = 0;
            _presentationJitterMsVE = 0;
        }
    }

    private void RecordPresentationStatisticsVE(long presentedAt)
    {
        double periodMs = 1000d / _presentationTimingVE.RefreshRateHzVE;
        lock (_gateVE)
        {
            if (_hasPresentationSampleVE)
            {
                _lastPresentIntervalMsVE = Math.Max(0,
                    (presentedAt - _lastPresentationTimestampVE) * 1000d / Stopwatch.Frequency);
                _presentationJitterMsVE = 0.9d * _presentationJitterMsVE +
                    0.1d * Math.Abs(_lastPresentIntervalMsVE - periodMs);
            }
            _hasPresentationSampleVE = true;
            _lastPresentationTimestampVE = presentedAt;
            _presentationWindowFramesVE++;
        }
    }

    private void ClearPrivacySurfaceOnUiVE()
    {
        try
        {
            StopPresentationWatchdogOnUiVE();
            _presentationTimingVE.ResetVE(Stopwatch.GetTimestamp());
            ResetPresentationStatisticsVE();
            _deviceVE?.ClearVE();
        }
        catch
        {
            // Privacy no debe disparar Recovery por un clear fallido.
        }
    }

    // ============================================================
    // METRICS
    // ============================================================

    private void PublishMetricsIfDueVE()
    {
        long now =
            Environment.TickCount64;

        long previous =
            Volatile.Read(
                ref _lastMetricsPublishTickVE);

        if (
            now - previous <
            MetricsPublishIntervalMsVE)
        {
            return;
        }

        if (
            Interlocked.CompareExchange(
                ref _lastMetricsPublishTickVE,
                now,
                previous) != previous)
        {
            return;
        }

        VERendererStatus current =
            StatusVE;

        /*
         * Una sola publicación aproximadamente cada 250 ms.
         */
        PublishStatusVE(
            current with
            {
                State =
                    VERendererStates.Running,
                HostAttached = true,
                RendererEnabled =
                    _deviceVE?.IsOpenVE == true,
                Backend =
                    _lastBackendVE,
                TextureWidth =
                    _lastWidthVE,
                TextureHeight =
                    _lastHeightVE,
                PixelFormat =
                    _lastPixelFormatVE,
                RotationDegrees =
                    Volatile.Read(
                        ref _rotationDegreesVE),
                Metrics =
                    VEMetricsSnapshot(),
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    _lastWidthVE > 0 &&
                    _lastHeightVE > 0
                        ? $"Video VisionEngine {_lastWidthVE}x{_lastHeightVE} activo."
                        : current.Message,
                LastError = null
            });
    }

    private VERendererMetrics VEMetricsSnapshot()
    {
        bool enabled = _presentationTimingVE.EnabledVE;
        double refreshRate = _presentationTimingVE.RefreshRateHzVE;
        double presentedFps, intervalMs, jitterMs;
        lock (_gateVE)
        {
            long now = Stopwatch.GetTimestamp();
            double elapsedSeconds = (now - _presentationWindowTimestampVE) / (double)Stopwatch.Frequency;
            if (!_startedVE)
                _presentedFpsVE = 0;
            else if (elapsedSeconds >= MetricsPublishIntervalMsVE / 1000d)
            {
                _presentedFpsVE = _presentationWindowFramesVE / elapsedSeconds;
                _presentationWindowFramesVE = 0;
                _presentationWindowTimestampVE = now;
            }
            presentedFps = _presentedFpsVE;
            intervalMs = _lastPresentIntervalMsVE;
            jitterMs = _presentationJitterMsVE;
        }
        return new VERendererMetrics(
            FramesQueued:
                Interlocked.Read(
                    ref _framesQueuedVE),

            FramesPresented:
                Interlocked.Read(
                    ref _framesPresentedVE),

            FramesDropped:
                Interlocked.Read(
                    ref _framesDroppedVE),

            RenderErrors:
                Interlocked.Read(
                    ref _renderErrorsVE),

            QueueDepth:
                _queueVE.CountVE,

            LastFrameAgeMs:
                _lastFrameAgeMsVE,

            LastRenderLatencyMs:
                _lastRenderLatencyMsVE,
            LastReceiveToPresentMs: _lastReceiveToPresentMsVE,
            LastPresentedSourcePtsUs: Volatile.Read(ref _lastPresentedSourcePtsUsVE),
            LastPresentedAtTimestamp: Volatile.Read(ref _lastPresentedAtTimestampVE),
            DynamicPresentationEnabled: enabled,
            TargetRefreshRateHz: refreshRate,
            PresentedFps: presentedFps,
            LastPresentIntervalMs: intervalMs,
            PresentationJitterMs: jitterMs,
            CompositionFallbacks: Interlocked.Read(ref _compositionFallbacksVE));
    }

    private void PublishStatusVE(
        VERendererStatus status)
    {
        EventHandler<VERendererStatus>?
            handler;

        lock (_gateVE)
        {
            _statusVE =
                status;

            handler =
                StatusChangedVE;
        }

        handler?
            .Invoke(
                this,
                status);
    }

    // ============================================================
    // STOP
    // ============================================================

    public async Task StopAsync(
        CancellationToken cancellationToken = default)
    {
        if (_disposedVE)
        {
            return;
        }

        _startedVE =
            false;

        int dropped =
            _queueVE.DrainVE();

        Interlocked.Add(
            ref _framesDroppedVE,
            dropped);

        VERendererSurface? surface =
            GetSurfaceVE();

        if (surface is not null)
        {
            await surface
                .Dispatcher
                .InvokeAsync(
                    ReleaseNativeOnUiVE,
                    DispatcherPriority.Send,
                    cancellationToken);
        }
        else
        {
            ReleaseNativeOnUiVE();
        }

        PublishStatusVE(
            VERendererStatus
                .CreateInitialVE() with
            {
                HostAttached =
                    surface is not null,

                Metrics =
                    VEMetricsSnapshot(),

                Message =
                    "Renderer VisionEngine detenido."
            });
    }

    private void ReleaseNativeVE(
        Dispatcher dispatcher)
    {
        if (dispatcher.CheckAccess())
        {
            ReleaseNativeOnUiVE();
        }
        else
        {
            dispatcher.Invoke(
                ReleaseNativeOnUiVE);
        }
    }

    private void ReleaseNativeOnUiVE()
    {
        UnhookCompositionEventsVE();

        _frameRendererVE?
            .Dispose();

        _frameRendererVE =
            null;

        _deviceVE?
            .Dispose();

        _deviceVE =
            null;
    }

    private VERendererSurface? GetSurfaceVE()
    {
        lock (_gateVE)
        {
            return _surfaceVE;
        }
    }

    private void ThrowIfDisposedVE()
    {
        ObjectDisposedException.ThrowIf(
            _disposedVE,
            this);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposedVE)
        {
            return;
        }

        await StopAsync()
            .ConfigureAwait(false);

        _queueVE.Dispose();

        _disposedVE =
            true;

        PublishStatusVE(
            StatusVE with
            {
                State =
                    VERendererStates.Disposed,
                RendererEnabled = false,
                UpdatedAtUtc =
                    DateTimeOffset.UtcNow,
                Message =
                    "Renderer VisionEngine liberado."
            });
    }
}
