using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace NOVORA.Linux.VisionEngine;

internal interface ILinuxVideoRenderer
{
    void Present(byte[] rgba, int width, int height);
    byte[] PresentSwap(byte[] rgba, int width, int height)
    {
        Present(rgba, width, height);
        return rgba;
    }
}

internal sealed class LinuxSdlVideoRenderer : ILinuxVideoRenderer, IDisposable
{
    private const uint SdlInitVideo = 0x00000020;
    private const ulong WindowResizable = 0x0000000000000020;
    private const ulong WindowHighPixelDensity = 0x0000000000002000;
    private const int TextureAccessStreaming = 1;
    private const int ScaleModeLinear = 1;
    private const uint SdlBlendModeBlend = 1;
    private IntPtr _library;
    private readonly SdlQuitSubSystem _quitSubSystem;
    private readonly SdlDestroyWindow _destroyWindow;
    private readonly SdlDestroyRenderer _destroyRenderer;
    private readonly SdlDestroyTexture _destroyTexture;
    private readonly SdlCreateTexture _createTexture;
    private readonly SdlUpdateTexture _updateTexture;
    private readonly SdlRenderClear _renderClear;
    private readonly SdlRenderTexture _renderTexture;
    private readonly SdlRenderPresent _renderPresent;
    private readonly SdlSetRenderDrawColor _setRenderDrawColor;
    private readonly SdlSetRenderDrawBlendMode _setRenderDrawBlendMode;
    private readonly SdlRenderFillRect _renderFillRect;
    private readonly SdlRenderRect _renderRect;
    private readonly SdlRenderLine _renderLine;
    private readonly SdlRenderDebugText? _renderDebugText;
    private readonly SdlSetRenderScale? _setRenderScale;
    private readonly SdlGetRendererName _getRendererName;
    private readonly SdlGetRenderOutputSize _getRenderOutputSize;
    private readonly SdlSetTextureScaleMode _setTextureScaleMode;
    private readonly SdlPumpEvents _pumpEvents;
    private readonly SdlGetError _getError;
    private IntPtr _destinationRect;
    private IntPtr _window;
    private IntPtr _renderer;
    private IntPtr _texture;
    private int _width;
    private int _height;
    private bool _initialized;
    private volatile bool _disposed;
    private int _disposeStarted;
    private long _framesPresented;
    private long _frameSequence;
    private readonly LinuxVisionSettings _settings;
    private readonly LinuxVisionInput _input = new();
    private readonly SdlPollEvent _pollEvent;
    private readonly SdlGetWindowProperties _getWindowProperties;
    private readonly SdlGetPointerProperty _getPointerProperty;
    private readonly SdlAddEventWatch _addEventWatch;
    private readonly SdlRemoveEventWatch _removeEventWatch;
    private readonly SdlGetWindowId _getWindowId;
    private readonly SdlGetWindowSize _getWindowSize;
    private readonly SdlStartTextInput _startTextInput;
    private readonly SdlStopTextInput _stopTextInput;
    private readonly SdlSetWindowFullscreen _setWindowFullscreen;
    private readonly SdlGetDisplayBounds _getDisplayBounds;
    private readonly SdlGetWindowPosition _getWindowPosition;
    private readonly SdlSetWindowTitle _setWindowTitle;
    private const string BaseWindowTitle = "NOVORA-LINK · VisionEngine";
    private readonly SdlSetRenderVSync _setRenderVSync;
    // Position is saved only after SDL reports a real move; Wayland never does, so 0,0 is never stored.
    private bool _positionKnown, _placementDirty;
    private long _lastMoveTicks;
    private DispatcherTimer? _eventTimer;   // fallback only when no display fd is exposed
    private LinuxDisplayWakeWatcher? _displayWake;
    private SdlEventFilter? _eventFilter;   // kept alive: SDL holds the native pointer
    private int _pumpQueued;
    private int _placementRecheckQueued;
    private bool _eventPumpStarted;
    private VideoSession? _session;
    private volatile bool _closed;
    private float _wheelHorizontal, _wheelVertical, _wheelX, _wheelY;
    private long _nextWheelAt;
    private int _wheelDrainQueued;
    public event Action<byte[]>? Input;
    public event Action? Closed;
    /// <summary>Ctrl+C (true) or Ctrl+V (false) in the video window; owned by ExchangeVE, never sent to Android as keys.</summary>
    public event Action<bool>? ClipboardShortcut;
    /// <summary>Files or folders dropped on the video window (SDL_EVENT_DROP_*), raised once per drop gesture.</summary>
    public event Action<string[]>? FilesDropped;
    public string? InputError { get; private set; }
    // Triple-buffer sin copia por fotograma: el decoder intercambia su buffer con _spareFrame/_pendingFrame,
    // la UI presenta el más reciente (latest-frame-wins) y _presentedFrame sirve también para capturas.
    private readonly object _frameGate = new();
    private byte[]? _pendingFrame;
    private int _pendingWidth, _pendingHeight;
    private byte[]? _presentedFrame;
    private int _presentedWidth, _presentedHeight;
    private byte[]? _spareFrame;
    private int _presentQueued;
    private Exception? _renderError;
    private readonly List<string> _drop = new();
    private bool _vsync;
    private bool _fullscreen;
    private readonly LinuxVisionOverlayBars _overlay = new();
    private DispatcherTimer? _overlayAnimTimer;
    public event Action<LinuxVisionOverlayAction>? OverlayAction;


    public LinuxSdlVideoRenderer(LinuxVisionSettings? settings = null)
    {
        _settings = settings ?? LinuxVisionSettings.Default;
        _vsync = _settings.VSync;
        _fullscreen = _settings.Fullscreen;
        _overlay.IsFullscreen = _fullscreen;
        _input.Frame += frame => Input?.Invoke(frame);
        _library = PlatformRuntime.LoadSdl3("VisionEngine");
        var init = Load<SdlInitSubSystem>("SDL_InitSubSystem");
        _quitSubSystem = Load<SdlQuitSubSystem>("SDL_QuitSubSystem");
        _destroyWindow = Load<SdlDestroyWindow>("SDL_DestroyWindow");
        _destroyRenderer = Load<SdlDestroyRenderer>("SDL_DestroyRenderer");
        _destroyTexture = Load<SdlDestroyTexture>("SDL_DestroyTexture");
        _createTexture = Load<SdlCreateTexture>("SDL_CreateTexture");
        _updateTexture = Load<SdlUpdateTexture>("SDL_UpdateTexture");
        _renderClear = Load<SdlRenderClear>("SDL_RenderClear");
        _renderTexture = Load<SdlRenderTexture>("SDL_RenderTexture");
        _renderPresent = Load<SdlRenderPresent>("SDL_RenderPresent");
        _setRenderDrawColor = Load<SdlSetRenderDrawColor>("SDL_SetRenderDrawColor");
        _setRenderDrawBlendMode = Load<SdlSetRenderDrawBlendMode>("SDL_SetRenderDrawBlendMode");
        _renderFillRect = Load<SdlRenderFillRect>("SDL_RenderFillRect");
        _renderRect = Load<SdlRenderRect>("SDL_RenderRect");
        _renderLine = Load<SdlRenderLine>("SDL_RenderLine");
        _renderDebugText = TryLoad<SdlRenderDebugText>("SDL_RenderDebugText");
        _setRenderScale = TryLoad<SdlSetRenderScale>("SDL_SetRenderScale");
        _getRendererName = Load<SdlGetRendererName>("SDL_GetRendererName");
        _getRenderOutputSize = Load<SdlGetRenderOutputSize>("SDL_GetRenderOutputSize");
        _setTextureScaleMode = Load<SdlSetTextureScaleMode>("SDL_SetTextureScaleMode");
        _pumpEvents = Load<SdlPumpEvents>("SDL_PumpEvents");
        _getError = Load<SdlGetError>("SDL_GetError");
        _createWindow = Load<SdlCreateWindow>("SDL_CreateWindow");
        _createRenderer = Load<SdlCreateRenderer>("SDL_CreateRenderer");
        _getPixelFormatForMasks = Load<SdlGetPixelFormatForMasks>("SDL_GetPixelFormatForMasks");

        _pollEvent = Load<SdlPollEvent>("SDL_PollEvent");
        _getWindowProperties = Load<SdlGetWindowProperties>("SDL_GetWindowProperties");
        _getPointerProperty = Load<SdlGetPointerProperty>("SDL_GetPointerProperty");
        _addEventWatch = Load<SdlAddEventWatch>("SDL_AddEventWatch");
        _removeEventWatch = Load<SdlRemoveEventWatch>("SDL_RemoveEventWatch");
        _getWindowId = Load<SdlGetWindowId>("SDL_GetWindowID");
        _getWindowSize = Load<SdlGetWindowSize>("SDL_GetWindowSize");
        _startTextInput = Load<SdlStartTextInput>("SDL_StartTextInput");
        _stopTextInput = Load<SdlStopTextInput>("SDL_StopTextInput");
        _setWindowFullscreen = Load<SdlSetWindowFullscreen>("SDL_SetWindowFullscreen");
        _getDisplayBounds = Load<SdlGetDisplayBounds>("SDL_GetDisplayBounds");
        _getWindowPosition = Load<SdlGetWindowPosition>("SDL_GetWindowPosition");
        _setWindowTitle = Load<SdlSetWindowTitle>("SDL_SetWindowTitle");
        _setRenderVSync = Load<SdlSetRenderVSync>("SDL_SetRenderVSync");
        _setClipboardText = Load<SdlSetClipboardText>("SDL_SetClipboardText");
        _getClipboardText = Load<SdlGetClipboardText>("SDL_GetClipboardText");
        _getClipboardData = Load<SdlGetClipboardData>("SDL_GetClipboardData");
        _free = Load<SdlFree>("SDL_free");

        _destinationRect = Marshal.AllocHGlobal(Marshal.SizeOf<SdlFRect>());
        try
        {
            InvokeOnUi(() =>
            {
                if (!LinuxSdlVideoDriver.InitVideo(_library, () => init(SdlInitVideo)))
                    throw CreateException("SDL_InitSubSystem(SDL_INIT_VIDEO)");
                _initialized = true;
            });
        }
        catch
        {
            if (_destinationRect != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_destinationRect);
                _destinationRect = IntPtr.Zero;
            }
            if (_library != IntPtr.Zero)
            {
                NativeLibrary.Free(_library);
                _library = IntPtr.Zero;
            }
            throw;
        }
    }

    private readonly SdlCreateWindow _createWindow;
    private readonly SdlCreateRenderer _createRenderer;
    private readonly SdlGetPixelFormatForMasks _getPixelFormatForMasks;
    private readonly SdlSetClipboardText _setClipboardText;
    private readonly SdlGetClipboardText _getClipboardText;
    private readonly SdlGetClipboardData _getClipboardData;
    private readonly SdlFree _free;

    public string Backend { get; private set; } = "Unavailable";
    public long FramesPresented => Interlocked.Read(ref _framesPresented);
    public int OutputWidth { get; private set; }
    public int OutputHeight { get; private set; }
    public int VideoWidth { get { lock (_frameGate) return _pendingFrame is not null ? _pendingWidth : _presentedWidth; } }
    public int VideoHeight { get { lock (_frameGate) return _pendingFrame is not null ? _pendingHeight : _presentedHeight; } }

    public void Present(byte[] rgba, int width, int height)
    {
        ValidateFrame(rgba, width, height);
        if (Dispatcher.UIThread.CheckAccess())
        {
            PresentOnUi(rgba, width, height);
            lock (_frameGate)
            {
                if (_presentedFrame is null || _presentedFrame.Length != rgba.Length)
                    _presentedFrame = new byte[rgba.Length];
                Buffer.BlockCopy(rgba, 0, _presentedFrame, 0, rgba.Length);
                _presentedWidth = width;
                _presentedHeight = height;
                _frameSequence++;
            }
            return;
        }

        byte[] copy;
        lock (_frameGate)
        {
            if (_pendingFrame is not null && _pendingFrame.Length == rgba.Length)
            {
                copy = _pendingFrame;
                _pendingFrame = null;
            }
            else if (_spareFrame is not null && _spareFrame.Length == rgba.Length)
            {
                copy = _spareFrame;
                _spareFrame = null;
            }
            else
            {
                copy = new byte[rgba.Length];
            }
        }
        Buffer.BlockCopy(rgba, 0, copy, 0, rgba.Length);
        EnqueueFrame(copy, width, height);
    }

    /// <summary>
    /// Intercambia el buffer del decoder con un buffer libre sin copiar bytes y publica el fotograma
    /// más reciente al hilo de UI sin bloquear la lectura de FFmpeg.
    /// </summary>
    public byte[] PresentSwap(byte[] rgba, int width, int height)
    {
        ValidateFrame(rgba, width, height);
        if (Dispatcher.UIThread.CheckAccess())
        {
            PresentOnUi(rgba, width, height);
            lock (_frameGate)
            {
                byte[]? recycle = _spareFrame is not null && _spareFrame.Length == rgba.Length
                    ? _spareFrame
                    : _presentedFrame is not null && _presentedFrame.Length == rgba.Length
                        ? _presentedFrame
                        : null;
                if (ReferenceEquals(recycle, _spareFrame))
                    _spareFrame = null;
                else
                    _spareFrame = _presentedFrame;
                _presentedFrame = rgba;
                _presentedWidth = width;
                _presentedHeight = height;
                _frameSequence++;
                return recycle ?? new byte[rgba.Length];
            }
        }

        return EnqueueFrame(rgba, width, height);
    }

    private void ValidateFrame(byte[] rgba, int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0 || rgba.Length != checked(width * height * 4))
            throw new InvalidDataException("El frame RGBA de VisionEngine tiene dimensiones inválidas.");
        if (_closed)
            throw new IOException("Se cerró la ventana de VisionEngine.");
        Exception? error = Volatile.Read(ref _renderError);
        if (error is not null)
            throw error;
    }

    private byte[] EnqueueFrame(byte[] incoming, int width, int height)
    {
        byte[]? recycle;
        lock (_frameGate)
        {
            if (_pendingFrame is not null && _pendingFrame.Length == incoming.Length)
            {
                // Si la UI aún no ha consumido el fotograma anterior, se descarta y se reutiliza su buffer.
                recycle = _pendingFrame;
            }
            else if (_spareFrame is not null && _spareFrame.Length == incoming.Length)
            {
                recycle = _spareFrame;
                _spareFrame = null;
            }
            else
            {
                recycle = null;
            }
            _pendingFrame = incoming;
            _pendingWidth = width;
            _pendingHeight = height;
            _frameSequence++;
        }

        if (Interlocked.Exchange(ref _presentQueued, 1) == 0)
            Dispatcher.UIThread.Post(DrainPendingFrameOnUi, DispatcherPriority.Render);

        return recycle ?? new byte[incoming.Length];
    }

    private void DrainPendingFrameOnUi()
    {
        Volatile.Write(ref _presentQueued, 0);
        if (_disposed || _closed)
            return;

        byte[]? frame;
        int width, height;
        lock (_frameGate)
        {
            frame = _pendingFrame;
            width = _pendingWidth;
            height = _pendingHeight;
            _pendingFrame = null;
        }

        if (frame is null)
            return;

        try
        {
            PresentOnUi(frame, width, height);
        }
        catch (Exception ex) when (!_disposed && !_closed)
        {
            Interlocked.CompareExchange(ref _renderError, ex, null);
        }
        finally
        {
            bool hasMore;
            lock (_frameGate)
            {
                if (_presentedFrame is not null && _presentedFrame.Length == frame.Length)
                    _spareFrame = _presentedFrame;
                _presentedFrame = frame;
                _presentedWidth = width;
                _presentedHeight = height;
                hasMore = _pendingFrame is not null;
            }

            if (hasMore && !_disposed && !_closed && Interlocked.Exchange(ref _presentQueued, 1) == 0)
                Dispatcher.UIThread.Post(DrainPendingFrameOnUi, DispatcherPriority.Render);
        }
    }

    /// <summary>Last decoded frame (RGBA, visible orientation) for still captures.</summary>
    public bool TryGetLastFrame(out byte[] rgba, out int width, out int height)
    {
        lock (_frameGate)
        {
            byte[]? source = _pendingFrame ?? _presentedFrame;
            if (source is null)
            {
                (rgba, width, height) = (Array.Empty<byte>(), 0, 0);
                return false;
            }
            rgba = (byte[])source.Clone();
            width = ReferenceEquals(source, _pendingFrame) ? _pendingWidth : _presentedWidth;
            height = ReferenceEquals(source, _pendingFrame) ? _pendingHeight : _presentedHeight;
            return true;
        }
    }

    /// <summary>Copies the latest decoded RGBA frame into a caller buffer only when a newer frame sequence exists.</summary>
    public bool TryCopyLatestFrame(ref long lastSequence, ref byte[]? rgbaBuffer, out int width, out int height, out bool updated)
    {
        lock (_frameGate)
        {
            byte[]? source = _pendingFrame ?? _presentedFrame;
            if (source is null)
            {
                (width, height, updated) = (0, 0, false);
                return false;
            }

            width = ReferenceEquals(source, _pendingFrame) ? _pendingWidth : _presentedWidth;
            height = ReferenceEquals(source, _pendingFrame) ? _pendingHeight : _presentedHeight;
            int required = width > 0 && height > 0 ? checked(width * height * 4) : 0;
            if (required == 0 || source.Length < required)
            {
                (width, height, updated) = (0, 0, false);
                return false;
            }

            long current = _frameSequence;
            if (current == lastSequence && rgbaBuffer is not null && rgbaBuffer.Length >= required)
            {
                updated = false;
                return true;
            }

            if (rgbaBuffer is null || rgbaBuffer.Length < required)
                rgbaBuffer = new byte[required];
            Buffer.BlockCopy(source, 0, rgbaBuffer, 0, required);
            lastSequence = current;
            updated = true;
            return true;
        }
    }

    /// <summary>Dynamic presentation can change during the session, as on Windows.</summary>
    public void SetVSync(bool enabled) => Dispatcher.UIThread.Post(() =>
    {
        if (_disposed || _vsync == enabled) return;
        _vsync = enabled;
        if (_renderer != IntPtr.Zero && !_setRenderVSync(_renderer, enabled ? 1 : 0))
        {
            _vsync = !enabled;
            InputError = CreateException("SDL_SetRenderVSync").Message;
        }
    });

    public void UpdateSession(VideoSession session) => InvokeOnUi(() =>
    {
        _session = session;
        _overlay.VideoInfoText = $"{session.Width}x{session.Height}";
        RefreshViewport();
    });

    public void SendNavigationKey(uint androidKeycode) => _input.NavigationKey(androidKeycode);

    public void SetOverlayState(bool audioMuted, bool recording, string? statusText = null)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || _closed) return;
            _overlay.IsAudioMuted = audioMuted;
            _overlay.IsRecording = recording;
            if (!string.IsNullOrWhiteSpace(statusText))
                _overlay.StatusText = statusText.Length > 42 ? statusText[..42] : statusText;
            if (_renderer != IntPtr.Zero && _texture != IntPtr.Zero)
                DrawCurrentFrame();
        });
    }

    public bool ToggleFullscreen()
    {
        bool result = false;
        InvokeOnUi(() =>
        {
            if (_disposed || _closed || _window == IntPtr.Zero) return;
            bool next = !_fullscreen;
            if (_setWindowFullscreen(_window, next))
            {
                _fullscreen = next;
                _overlay.IsFullscreen = next;
                RefreshViewport();
                DrawCurrentFrame();
                result = next;
            }
        });
        return result;
    }

    private void RefreshViewport()
    {
        if (_window == IntPtr.Zero || _session is null) return;
        if (!_getWindowSize(_window, out int width, out int height) ||
            !_getRenderOutputSize(_renderer, out int pixelsWidth, out int pixelsHeight)) return;
        _input.UpdateViewport(_session, width, height, pixelsWidth, pixelsHeight);
    }

    /// <summary>
    /// Shows a short state line in the VisionEngine title (FILES state, refused drops). Safe from any thread:
    /// the change is posted to the UI thread that owns the SDL window.
    /// </summary>
    public void SetStatus(string text)
    {
        string line = string.IsNullOrWhiteSpace(text) ? "" : text.Trim();
        if (line.Length > 160) line = line[..160] + "…";
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || _closed || _window == IntPtr.Zero) return;
            _setWindowTitle(_window, line.Length == 0 ? BaseWindowTitle : BaseWindowTitle + " — " + line);
            _overlay.StatusText = line.Length == 0 ? "VisionEngine" : line.Length > 42 ? line[..42] : line;
            if (_renderer != IntPtr.Zero && _texture != IntPtr.Zero)
                DrawCurrentFrame();
        });
    }

    /// <summary>Saves the position once the user stops dragging, so a drag does not write the file per event.</summary>
    private void FlushWindowPlacement()
    {
        if (!_placementDirty) return;
        long quietFor = Environment.TickCount64 - _lastMoveTicks;
        if (quietFor < 500)
        {
            // Si el usuario deja de mover la ventana no llega otro evento que vuelva a bombear: se programa una comprobación al terminar la calma.
            if (Interlocked.Exchange(ref _placementRecheckQueued, 1) == 0)
                _ = Task.Delay((int)(500 - quietFor) + 20).ContinueWith(_ =>
                {
                    Volatile.Write(ref _placementRecheckQueued, 0);
                    RequestPump();
                }, TaskScheduler.Default);
            return;
        }
        SaveWindowPlacement();
    }

    private void SaveWindowPlacement()
    {
        _placementDirty = false;
        if (!_positionKnown || _window == IntPtr.Zero) return;
        if (_getWindowPosition(_window, out int x, out int y))
            LinuxVisionWindowPlacement.Save(x, y);
    }

    private void PresentOnUi(byte[] rgba, int width, int height)
    {
        if (_closed) throw new IOException("Se cerró la ventana de VisionEngine.");
        EnsureSurface(width, height);
        GCHandle pinned = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        try
        {
            if (!_updateTexture(_texture, IntPtr.Zero, pinned.AddrOfPinnedObject(), checked(width * 4)))
                throw CreateException("SDL_UpdateTexture");
        }
        finally
        {
            pinned.Free();
        }

        DrawCurrentFrame();
        Interlocked.Increment(ref _framesPresented);
    }

    /// <summary>
    /// Redraws the texture already uploaded. Window moves and scale changes alter the letterbox even
    /// when the phone sends no new frame, so the image must be fitted again without waiting for one.
    /// </summary>
    private void DrawCurrentFrame()
    {
        if (_renderer == IntPtr.Zero || _texture == IntPtr.Zero) return;
        if (!_getRenderOutputSize(_renderer, out int outputWidth, out int outputHeight))
            throw CreateException("SDL_GetRenderOutputSize");
        OutputWidth = outputWidth;
        OutputHeight = outputHeight;
        if (outputWidth <= 0 || outputHeight <= 0)
            return;

        float scale = Math.Min(outputWidth / (float)_width, outputHeight / (float)_height);
        float destinationWidth = _width * scale;
        float destinationHeight = _height * scale;
        Marshal.StructureToPtr(new SdlFRect(
            (outputWidth - destinationWidth) / 2,
            (outputHeight - destinationHeight) / 2,
            destinationWidth,
            destinationHeight), _destinationRect, false);

        _setRenderDrawColor(_renderer, 0, 0, 0, 255);
        if (!_renderClear(_renderer) || !_renderTexture(_renderer, _texture, IntPtr.Zero, _destinationRect))
            throw CreateException("SDL_RenderTexture");
        DrawOverlayBars(outputWidth, outputHeight);
        _renderPresent(_renderer);
    }

    private void DrawOverlayBars(int outputWidth, int outputHeight)
    {
        if (_window == IntPtr.Zero || !_getWindowSize(_window, out int winW, out int winH) || winW <= 0 || winH <= 0)
            return;
        float scaleX = outputWidth / (float)winW;
        float scaleY = outputHeight / (float)winH;
        _setRenderDrawBlendMode(_renderer, SdlBlendModeBlend);

        // Top bar
        float topH = _overlay.CurrentTopHeight;
        byte topAlpha = (byte)(185 + (int)(55 * _overlay.TopProgress));
        var topBg = new SdlFRect(0f, 0f, outputWidth, topH * scaleY);
        _setRenderDrawColor(_renderer, 15, 23, 42, topAlpha);
        _renderFillRect(_renderer, ref topBg);
        _setRenderDrawColor(_renderer, 51, 65, 85, (byte)(140 + (int)(90 * _overlay.TopProgress)));
        _renderLine(_renderer, 0f, topH * scaleY - 1f, outputWidth, topH * scaleY - 1f);

        if (_overlay.TopProgress < 0.35f)
        {
            float handleW = 42f * scaleX;
            float handleH = Math.Max(2f, 3f * scaleY);
            var handle = new SdlFRect((outputWidth - handleW) / 2f, (topH * scaleY - handleH) / 2f, handleW, handleH);
            _setRenderDrawColor(_renderer, 148, 163, 184, (byte)(190 * (1f - _overlay.TopProgress / 0.35f)));
            _renderFillRect(_renderer, ref handle);
        }
        else
        {
            byte contentAlpha = (byte)Math.Clamp((int)((_overlay.TopProgress - 0.35f) / 0.65f * 255f), 0, 255);
            IReadOnlyList<LinuxOverlayButton> topButtons = _overlay.ComputeTopButtons(winW, topH);
            DrawOverlayButtons(topButtons, scaleX, scaleY, contentAlpha);

            string title = _overlay.IsRecording ? "REC · " + _overlay.StatusText : _overlay.StatusText;
            float maxTitleW = topButtons.Count > 0 ? topButtons[0].Rect.X - 18f : winW - 20f;
            if (maxTitleW > 48f)
            {
                int maxChars = Math.Max(4, (int)(maxTitleW / 8f));
                if (title.Length > maxChars) title = title[..maxChars];
                DrawOverlayText(12f, (topH - 8f) / 2f, title, scaleX, scaleY,
                    _overlay.IsRecording ? (byte)248 : (byte)226,
                    _overlay.IsRecording ? (byte)113 : (byte)232,
                    _overlay.IsRecording ? (byte)113 : (byte)240,
                    contentAlpha);
            }
        }

        // Bottom bar
        float botH = _overlay.CurrentBottomHeight;
        float botTop = winH - botH;
        byte botAlpha = (byte)(185 + (int)(55 * _overlay.BottomProgress));
        var botBg = new SdlFRect(0f, botTop * scaleY, outputWidth, botH * scaleY);
        _setRenderDrawColor(_renderer, 15, 23, 42, botAlpha);
        _renderFillRect(_renderer, ref botBg);
        _setRenderDrawColor(_renderer, 51, 65, 85, (byte)(140 + (int)(90 * _overlay.BottomProgress)));
        _renderLine(_renderer, 0f, botTop * scaleY, outputWidth, botTop * scaleY);

        if (_overlay.BottomProgress < 0.35f)
        {
            float handleW = 42f * scaleX;
            float handleH = Math.Max(2f, 3f * scaleY);
            var handle = new SdlFRect((outputWidth - handleW) / 2f, botTop * scaleY + (botH * scaleY - handleH) / 2f, handleW, handleH);
            _setRenderDrawColor(_renderer, 148, 163, 184, (byte)(190 * (1f - _overlay.BottomProgress / 0.35f)));
            _renderFillRect(_renderer, ref handle);
        }
        else
        {
            byte contentAlpha = (byte)Math.Clamp((int)((_overlay.BottomProgress - 0.35f) / 0.65f * 255f), 0, 255);
            IReadOnlyList<LinuxOverlayButton> botButtons = _overlay.ComputeBottomButtons(winW, winH, botH);
            DrawOverlayButtons(botButtons, scaleX, scaleY, contentAlpha);

            if (!string.IsNullOrEmpty(_overlay.VideoInfoText) && winW >= 420)
            {
                float textX = winW - 12f - _overlay.VideoInfoText.Length * 8f;
                float lastBtnRight = botButtons.Count > 0 ? botButtons[^1].Rect.X + botButtons[^1].Rect.W + 10f : 0f;
                if (textX > lastBtnRight)
                    DrawOverlayText(textX, botTop + (botH - 8f) / 2f, _overlay.VideoInfoText, scaleX, scaleY, 148, 163, 184, contentAlpha);
            }
        }
    }

    private void DrawOverlayButtons(IReadOnlyList<LinuxOverlayButton> buttons, float scaleX, float scaleY, byte alpha)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            LinuxOverlayButton btn = buttons[i];
            bool hovered = _overlay.HoveredAction == btn.Action;
            bool pressed = _overlay.PressedAction == btn.Action;
            var rect = new SdlFRect(btn.Rect.X * scaleX, btn.Rect.Y * scaleY, btn.Rect.W * scaleX, btn.Rect.H * scaleY);

            if (btn.Danger && (hovered || btn.Active))
                _setRenderDrawColor(_renderer, 220, 38, 38, (byte)(alpha * (pressed ? 0.95f : 0.78f)));
            else if (pressed)
                _setRenderDrawColor(_renderer, 59, 130, 246, (byte)(alpha * 0.85f));
            else if (hovered)
                _setRenderDrawColor(_renderer, 59, 130, 246, (byte)(alpha * 0.45f));
            else if (btn.Active)
                _setRenderDrawColor(_renderer, 37, 99, 235, (byte)(alpha * 0.55f));
            else
                _setRenderDrawColor(_renderer, 30, 41, 59, (byte)(alpha * 0.78f));
            _renderFillRect(_renderer, ref rect);

            if (hovered || btn.Active)
                _setRenderDrawColor(_renderer, btn.Danger ? (byte)248 : (byte)96, btn.Danger ? (byte)113 : (byte)165, btn.Danger ? (byte)113 : (byte)250, alpha);
            else
                _setRenderDrawColor(_renderer, 71, 85, 105, (byte)(alpha * 0.8f));
            _renderRect(_renderer, ref rect);

            float textX = btn.Rect.X + Math.Max(4f, (btn.Rect.W - btn.Label.Length * 8f) / 2f);
            float textY = btn.Rect.Y + (btn.Rect.H - 8f) / 2f;
            DrawOverlayText(textX, textY, btn.Label, scaleX, scaleY, 241, 245, 249, alpha);
        }
    }

    private void DrawOverlayText(float logicalX, float logicalY, string text, float scaleX, float scaleY, byte r, byte g, byte b, byte a)
    {
        if (_renderDebugText is null || string.IsNullOrEmpty(text))
            return;
        _setRenderDrawColor(_renderer, r, g, b, a);
        bool scaled = _setRenderScale is not null && (Math.Abs(scaleX - 1f) > 0.01f || Math.Abs(scaleY - 1f) > 0.01f);
        if (scaled)
            _setRenderScale!(_renderer, scaleX, scaleY);
        _renderDebugText(_renderer, logicalX, logicalY, text);
        if (scaled)
            _setRenderScale!(_renderer, 1f, 1f);
    }

    private void EnsureOverlayAnimationTimer()
    {
        if (_disposed || _closed) return;
        if (_overlayAnimTimer is null)
        {
            _overlayAnimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _overlayAnimTimer.Tick += (_, _) =>
            {
                if (_disposed || _closed || _renderer == IntPtr.Zero)
                {
                    _overlayAnimTimer?.Stop();
                    return;
                }
                (bool changed, bool animating) = _overlay.StepAnimation(Environment.TickCount64);
                if (changed && _texture != IntPtr.Zero)
                    DrawCurrentFrame();
                if (!animating)
                    _overlayAnimTimer?.Stop();
            };
        }
        if (!_overlayAnimTimer.IsEnabled)
            _overlayAnimTimer.Start();
    }

    private void EnsureSurface(int width, int height)
    {
        if (_renderer != IntPtr.Zero && _texture != IntPtr.Zero && _width == width && _height == height)
            return;

        if (_texture != IntPtr.Zero)
        {
            _destroyTexture(_texture);
            _texture = IntPtr.Zero;
        }

        if (_window == IntPtr.Zero)
        {
            uint monitorId = ResolveMonitorOrDefault(_settings);
            // An explicit monitor wins; otherwise reopen where the window was last closed.
            LinuxVisionWindowPlacement? placement = monitorId == 0 ? LinuxVisionWindowPlacement.Load() : null;
            _window = monitorId != 0
                ? CreateWindowOnMonitor(width, height, monitorId)
                : placement is not null
                    ? CreateWindowAt(width, height, placement.X, placement.Y)
                    : _createWindow("NOVORA-LINK · VisionEngine", width, height, WindowResizable | WindowHighPixelDensity);
            if (_window == IntPtr.Zero)
                throw CreateException("SDL_CreateWindow");
            if (_settings.Fullscreen && !_setWindowFullscreen(_window, true))
                throw CreateException("SDL_SetWindowFullscreen");
            if (_settings.RemoteInput && !_startTextInput(_window))
                throw CreateException("SDL_StartTextInput");
        }
        if (_renderer == IntPtr.Zero)
        {
            string? rendererName = Environment.GetEnvironmentVariable("NOVORA_SDL_RENDERER");
            if (string.IsNullOrWhiteSpace(rendererName))
                rendererName = null;
            else
                rendererName = rendererName.Trim();
            _renderer = _createRenderer(_window, rendererName);
            if (_renderer == IntPtr.Zero)
                throw CreateException("SDL_CreateRenderer");
            Backend = Marshal.PtrToStringUTF8(_getRendererName(_renderer)) ?? "Unknown";
            if (_vsync && !_setRenderVSync(_renderer, 1))
                throw CreateException("El renderer seleccionado no admite sincronización de presentación");
        }

        uint pixelFormat = _getPixelFormatForMasks(32,
            0x000000ff, 0x0000ff00, 0x00ff0000, 0xff000000);
        if (pixelFormat == 0)
            throw CreateException("SDL_GetPixelFormatForMasks");
        _texture = _createTexture(_renderer, pixelFormat, TextureAccessStreaming, width, height);
        if (_texture == IntPtr.Zero)
            throw CreateException("SDL_CreateTexture");
        if (!_setTextureScaleMode(_texture, ScaleModeLinear))
            throw CreateException("SDL_SetTextureScaleMode");
        _width = width;
        _height = height;
        _session ??= new VideoSession(width, height, 0, 16 * 1024 * 1024);
        RefreshViewport();
        // La bomba arranca solo cuando el renderer ya existe: si la creación falla, no queda una bomba sin renderer.
        if (!_eventPumpStarted)
        {
            _eventPumpStarted = true;
            StartEventPump();
        }
    }

    /// <summary>
    /// A monitor saved under another SDL driver can have a different name or ID (Wayland "Pantalla integrada"
    /// is "eDP-1" under XWayland). Opening VisionEngine on the default monitor beats refusing to open at all;
    /// the user can choose the monitor again on the VisionEngine page.
    /// </summary>
    private static uint ResolveMonitorOrDefault(LinuxVisionSettings settings)
    {
        if (settings.MonitorId == 0 && string.IsNullOrWhiteSpace(settings.MonitorName)) return 0;
        try { return LinuxSdlDevices.ResolveMonitorId(settings.MonitorId, settings.MonitorName); }
        catch (InvalidOperationException) when (!string.IsNullOrWhiteSpace(settings.MonitorName)) { return 0; }
    }

    private IntPtr CreateWindowOnMonitor(int width, int height, uint monitorId)
    {
        if (!_getDisplayBounds(monitorId, out SdlRect bounds))
            throw CreateException("El monitor seleccionado ya no está disponible; selecciona el predeterminado");
        return CreateWindowAt(width, height,
            bounds.X + Math.Max(0, (bounds.W - width) / 2),
            bounds.Y + Math.Max(0, (bounds.H - height) / 2));
    }

    private IntPtr CreateWindowAt(int width, int height, int x, int y)
    {
        var createProperties = Load<SdlCreateProperties>("SDL_CreateProperties");
        var destroyProperties = Load<SdlDestroyProperties>("SDL_DestroyProperties");
        var setNumber = Load<SdlSetNumberProperty>("SDL_SetNumberProperty");
        var setString = Load<SdlSetStringProperty>("SDL_SetStringProperty");
        var setBoolean = Load<SdlSetBooleanProperty>("SDL_SetBooleanProperty");
        var createWindow = Load<SdlCreateWindowWithProperties>("SDL_CreateWindowWithProperties");
        uint properties = createProperties();
        if (properties == 0) throw CreateException("SDL_CreateProperties");
        try
        {
            // Initial placement works on Wayland; moving a normal window after creation does not.
            if (!setString(properties, "SDL.window.create.title", "NOVORA-LINK · VisionEngine") ||
                !setNumber(properties, "SDL.window.create.width", width) ||
                !setNumber(properties, "SDL.window.create.height", height) ||
                !setNumber(properties, "SDL.window.create.x", x) ||
                !setNumber(properties, "SDL.window.create.y", y) ||
                !setBoolean(properties, "SDL.window.create.resizable", true) ||
                !setBoolean(properties, "SDL.window.create.high_pixel_density", true))
                throw CreateException("No se pudo configurar la ventana del monitor seleccionado");
            return createWindow(properties);
        }
        finally { destroyProperties(properties); }
    }

    /// <summary>
    /// Event-driven pump: the display fd wakes the UI thread when data arrives, and an SDL event
    /// watch wakes it when SDL queues an event read during another call (e.g. presentation).
    /// Without a display fd (neither Wayland nor X11 exposed) it falls back to the 8 ms timer.
    /// </summary>
    private void StartEventPump()
    {
        uint props = _getWindowProperties(_window);
        IntPtr wayland = props == 0 ? IntPtr.Zero : _getPointerProperty(props, "SDL.window.wayland.display", IntPtr.Zero);
        IntPtr x11 = props == 0 || wayland != IntPtr.Zero ? IntPtr.Zero : _getPointerProperty(props, "SDL.window.x11.display", IntPtr.Zero);
        _displayWake = LinuxDisplayWakeWatcher.TryCreate(wayland, x11, RequestPump, OnDisplayWakeFailed);
        _eventFilter = (_, _) => { RequestPump(); return true; };
        if (!_addEventWatch(_eventFilter, IntPtr.Zero))
            throw CreateException("SDL_AddEventWatch");
        if (_displayWake is not null)
        {
            _displayWake.Start();
            return;
        }
        EnableTimerFallback();
    }

    /// <summary>Respaldo de la bomba: un temporizador de 8 ms en el hilo de UI.</summary>
    private void EnableTimerFallback()
    {
        if (_disposed || _closed || _eventTimer is not null) return;
        _eventTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Input, (_, _) => OnPump());
        _eventTimer.Start();
    }

    // Llamado desde el hilo del watcher: el respaldo por temporizador se activa en el hilo de UI.
    private void OnDisplayWakeFailed()
    {
        try { Dispatcher.UIThread.Post(EnableTimerFallback, DispatcherPriority.Input); }
        catch (Exception) { /* el dispatcher ya se está apagando */ }
    }

    /// <summary>Coalesces wake-ups: at most one pump is queued on the UI thread at a time. Returns false if one was already queued.</summary>
    private bool RequestPump()
    {
        if (_closed || _disposed) return false;
        if (Interlocked.Exchange(ref _pumpQueued, 1) != 0) return false;
        try
        {
            Dispatcher.UIThread.Post(OnPump, DispatcherPriority.Input);
            return true;
        }
        catch (Exception)
        {
            // Si el dispatcher no acepta la bomba, se libera la bandera para que una petición posterior sí pueda encolarse.
            Volatile.Write(ref _pumpQueued, 0);
            return false;
        }
    }

    private void OnPump()
    {
        Volatile.Write(ref _pumpQueued, 0);
        PollEvents();
        FlushWindowPlacement();
    }

    private void ScheduleWheelDrain(long delayMs)
    {
        if (_closed || _disposed) return;
        if (Interlocked.CompareExchange(ref _wheelDrainQueued, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay((int)Math.Clamp(delayMs, 1L, 100L)).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref _wheelDrainQueued, 0);
            }
            RequestPump();
        });
    }

    private void StopEventPump()
    {
        _displayWake?.Dispose();
        _displayWake = null;
        _eventTimer?.Stop();
        _eventTimer = null;
        _overlayAnimTimer?.Stop();
        _overlayAnimTimer = null;
        if (_eventFilter is not null)
        {
            _removeEventWatch(_eventFilter, IntPtr.Zero);
            _eventFilter = null;
        }
    }

    private void PollEvents()
    {
        if (_disposed || _closed || _window == IntPtr.Zero) return;
        try
        {
            uint id = _getWindowId(_window);
            RefreshViewport();
            // Bound work per UI tick, preserving queued events for the next tick.
            int count = 0;
            for (; count < 256 && _pollEvent(out SdlEvent e); count++)
            {
                if (e.Type == 0x100 || e.WindowId == id && e.Type == 0x210)
                {
                    SaveWindowPlacement();
                    _input.ReleaseAll();
                    _closed = true;
                    StopEventPump();
                    Closed?.Invoke();
                    return;
                }
                if (e.Type is 0x1000 or 0x1002 or 0x1003)
                {
                    if (e.WindowId == id || e.WindowId == 0)
                        HandleDrop(e);
                    continue;
                }
                if (e.WindowId != id) continue;
                // Exposed, moved, resized and pixel-size changes: refit the image and mapping now.
                if (e.Type is 0x204 or 0x205 or 0x206 or 0x207)
                {
                    if (e.Type == 0x205)
                    {
                        _positionKnown = true;
                        _placementDirty = true;
                        _lastMoveTicks = Environment.TickCount64;
                    }
                    RefreshViewport();
                    DrawCurrentFrame();
                    continue;
                }
                if (e.Type == 0x300 && IsClipboardShortcut(e.Scancode, e.Modifiers, out bool copy))
                {
                    if (e.Repeat == 0) ClipboardShortcut?.Invoke(copy);
                    continue;
                }
                if (e.Type is 0x20d or 0x20f)
                {
                    if (e.Type == 0x20f)
                    {
                        _input.ReleaseAll();
                        _wheelHorizontal = _wheelVertical = 0;
                    }
                    if (_overlay.PointerLeave(Environment.TickCount64))
                    {
                        EnsureOverlayAnimationTimer();
                        DrawCurrentFrame();
                    }
                    continue;
                }
                if (e.Type == 0x400)
                {
                    if (_getWindowSize(_window, out int winW, out int winH) &&
                        _overlay.UpdatePointer(e.MotionX, e.MotionY, winW, winH, Environment.TickCount64))
                    {
                        EnsureOverlayAnimationTimer();
                        DrawCurrentFrame();
                    }
                    if (_settings.RemoteInput && _overlay.PressedAction == LinuxVisionOverlayAction.None)
                        _input.Motion(e.MotionX, e.MotionY);
                    continue;
                }
                if (e.Type is 0x401 or 0x402)
                {
                    bool down = e.Type == 0x401;
                    if (_getWindowSize(_window, out int winW, out int winH) &&
                        _overlay.HandleButton(e.Button, down, e.ButtonX, e.ButtonY, winW, winH, Environment.TickCount64, out LinuxVisionOverlayAction triggered))
                    {
                        EnsureOverlayAnimationTimer();
                        DrawCurrentFrame();
                        if (triggered != LinuxVisionOverlayAction.None)
                            OverlayAction?.Invoke(triggered);
                        continue;
                    }
                    if (_settings.RemoteInput)
                        _input.Button(e.Button, down, e.ButtonX, e.ButtonY);
                    continue;
                }
                if (!_settings.RemoteInput) continue;
                switch (e.Type)
                {
                    case 0x300: case 0x301:
                        _input.Key(e.Scancode, e.Modifiers, e.Type == 0x300, e.Repeat != 0);
                        break;
                    case 0x303:
                        _input.Text(Marshal.PtrToStringUTF8(e.Text) ?? string.Empty);
                        break;
                    case 0x403:
                        float direction = e.WheelDirection == 1 ? -1 : 1;
                        _wheelHorizontal += e.WheelX * direction;
                        _wheelVertical += e.WheelY * direction;
                        _wheelX = e.WheelMouseX;
                        _wheelY = e.WheelMouseY;
                        break;
                }
            }
            // Si se llegó al límite puede quedar cola en SDL; sin otra vuelta esperaría al siguiente aviso.
            if (count == 256) RequestPump();
            // Accessibility consumes gestures, not raw HID deltas. Coalesce touchpad updates
            // into one gesture window without truncating the fractional delta to an integer.
            if ((_wheelHorizontal != 0 || _wheelVertical != 0) && Environment.TickCount64 >= _nextWheelAt)
            {
                _input.Scroll(_wheelX, _wheelY, _wheelHorizontal, _wheelVertical, false);
                _wheelHorizontal = _wheelVertical = 0;
                _nextWheelAt = Environment.TickCount64 + 80;
            }
            else if (_wheelHorizontal != 0 || _wheelVertical != 0)
            {
                ScheduleWheelDrain(Math.Max(1L, _nextWheelAt - Environment.TickCount64));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            InputError = ex.Message;
            _closed = true;
            StopEventPump();
            Closed?.Invoke();
        }
    }

    // SDL scancodes 6/25 are the physical C/V keys; Ctrl (or Cmd on macOS) without Alt/AltGr.
    internal static bool IsClipboardShortcut(int scancode, ushort modifiers, out bool copy)
    {
        copy = scancode == 6;
        ushort primaryMask = PlatformRuntime.IsMacOS ? (ushort)0x0cc0 : (ushort)0x00c0;
        return scancode is 6 or 25 && (modifiers & primaryMask) != 0 && (modifiers & 0x0300) == 0;
    }

    private void HandleDrop(SdlEvent e)
    {
        switch (e.Type)
        {
            case 0x1002: _drop.Clear(); break;
            case 0x1000:
                // SDL owns the string only until the next poll; copy and normalize file:// URIs now.
                if (Marshal.PtrToStringUTF8(e.DropData) is { Length: > 0 } raw && _drop.Count < 4096)
                {
                    string path = NormalizeDropPath(raw);
                    if (path.Length > 0) _drop.Add(path);
                }
                break;
            case 0x1003:
                if (_drop.Count > 0) FilesDropped?.Invoke(_drop.ToArray());
                _drop.Clear();
                break;
        }
    }

    internal static string NormalizeDropPath(string raw)
    {
        string trimmed = raw.Trim().TrimEnd('\0');
        if (trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) && uri.IsFile)
            return uri.LocalPath;
        return trimmed;
    }

    /// <summary>Sets the clipboard through SDL while the SDL video window holds Wayland/X11 focus.</summary>
    public bool TrySetClipboardText(string text)
    {
        if (_disposed || _closed) return false;
        bool ok = false;
        if (!TryInvokeOnUi(() => { if (!_disposed && !_closed) ok = _setClipboardText(text ?? string.Empty); }, TimeSpan.FromMilliseconds(500)))
            return false;
        return ok;
    }

    /// <summary>Reads clipboard text through SDL while the SDL video window holds Wayland/X11 focus.</summary>
    public string? TryGetClipboardText()
    {
        if (_disposed || _closed) return null;
        string? result = null;
        TryInvokeOnUi(() =>
        {
            if (_disposed || _closed) return;
            IntPtr ptr = _getClipboardText();
            if (ptr == IntPtr.Zero) return;
            try { result = Marshal.PtrToStringUTF8(ptr); }
            finally { _free(ptr); }
        }, TimeSpan.FromMilliseconds(500));
        return result;
    }

    /// <summary>Reads raw MIME data (e.g. text/uri-list or x-special/gnome-copied-files) through SDL.</summary>
    public byte[]? TryGetClipboardData(string mimeType)
    {
        if (_disposed || _closed || string.IsNullOrWhiteSpace(mimeType)) return null;
        byte[]? result = null;
        TryInvokeOnUi(() =>
        {
            if (_disposed || _closed) return;
            IntPtr ptr = _getClipboardData(mimeType, out nuint size);
            if (ptr == IntPtr.Zero) return;
            try
            {
                if (size is > 0 and <= 1_048_576)
                {
                    result = new byte[(int)size];
                    Marshal.Copy(ptr, result, 0, (int)size);
                }
            }
            finally { _free(ptr); }
        }, TimeSpan.FromMilliseconds(500));
        return result;
    }

    private static void InvokeOnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.InvokeAsync(action).GetAwaiter().GetResult();
    }

    private T Load<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));

    private T? TryLoad<T>(string name) where T : Delegate =>
        NativeLibrary.TryGetExport(_library, name, out IntPtr export)
            ? Marshal.GetDelegateForFunctionPointer<T>(export)
            : null;

    private InvalidOperationException CreateException(string operation)
    {
        IntPtr error = _getError();
        return new InvalidOperationException(
            $"{operation} falló: {(error == IntPtr.Zero ? "error SDL desconocido" : Marshal.PtrToStringUTF8(error))}");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
            return;
        // Espera acotada: si la UI no responde en 2 s (apagándose o bloqueada), no se espera indefinidamente.
        // En ese caso NO se libera nada aquí: la biblioteca SDL y los recursos nativos pueden seguir en uso
        // por trabajo ya encolado en la UI. _closed impide nuevos presentados y sondeos; el hilo de watcher se
        // detiene desde aquí (no toca SDL ni el dispatcher). Si la UI termina después, ReleaseOnUiVE libera
        // ventana, renderer, textura, rectángulo y biblioteca en el hilo correcto.
        if (!TryInvokeOnUi(ReleaseOnUiVE, TimeSpan.FromSeconds(2)))
        {
            _closed = true;
            _displayWake?.Dispose();
        }
    }

    private void ReleaseOnUiVE()
    {
        if (_disposed) return;
        _disposed = true;
        _closed = true;
        StopEventPump();
        _input.ReleaseAll();
        if (_window != IntPtr.Zero && _settings.RemoteInput) _stopTextInput(_window);
        if (_texture != IntPtr.Zero)
        {
            _destroyTexture(_texture);
            _texture = IntPtr.Zero;
        }
        if (_renderer != IntPtr.Zero)
        {
            _destroyRenderer(_renderer);
            _renderer = IntPtr.Zero;
        }
        if (_window != IntPtr.Zero)
        {
            _destroyWindow(_window);
            _window = IntPtr.Zero;
        }
        if (_initialized)
        {
            _quitSubSystem(SdlInitVideo);
            _initialized = false;
        }
        if (_destinationRect != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_destinationRect);
            _destinationRect = IntPtr.Zero;
        }
        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }

    /// <summary>Ejecuta en el hilo de UI y espera como máximo <paramref name="timeout"/>; false si no terminó a tiempo o falló.</summary>
    private static bool TryInvokeOnUi(Action action, TimeSpan timeout)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return true;
        }
        // Sin using: si se agota el tiempo, la acción aún puede terminar y señalar este evento.
        var done = new ManualResetEventSlim(false);
        Dispatcher.UIThread.Post(() =>
        {
            try { action(); }
            finally { done.Set(); }
        }, DispatcherPriority.Send);
        return done.Wait(timeout);
    }

    // SDL 3.2 ABI: fixed-size event union; text pointer is copied before the next poll.
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    private struct SdlEvent
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(16)] public uint WindowId;
        [FieldOffset(24)] public int Scancode;
        [FieldOffset(32)] public ushort Modifiers;
        [FieldOffset(37)] public byte Repeat;
        [FieldOffset(24)] public IntPtr Text;
        [FieldOffset(28)] public float MotionX;
        [FieldOffset(32)] public float MotionY;
        [FieldOffset(24)] public byte Button;
        [FieldOffset(28)] public float ButtonX;
        [FieldOffset(32)] public float ButtonY;
        [FieldOffset(24)] public float WheelX;
        [FieldOffset(28)] public float WheelY;
        [FieldOffset(32)] public uint WheelDirection;
        [FieldOffset(36)] public float WheelMouseX;
        [FieldOffset(40)] public float WheelMouseY;
        [FieldOffset(40)] public IntPtr DropData;
    }
    [StructLayout(LayoutKind.Sequential)] private struct SdlRect { public int X, Y, W, H; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlPollEvent(out SdlEvent e);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint SdlGetWindowProperties(IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr SdlGetPointerProperty(uint props, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, IntPtr defaultValue);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlAddEventWatch(SdlEventFilter filter, IntPtr userdata);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlEventFilter(IntPtr userdata, IntPtr evt);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SdlRemoveEventWatch(SdlEventFilter filter, IntPtr userdata);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint SdlGetWindowId(IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlGetWindowSize(IntPtr window, out int w, out int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlStartTextInput(IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlStopTextInput(IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint SdlCreateProperties();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SdlDestroyProperties(uint properties);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr SdlCreateWindowWithProperties(uint properties);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetNumberProperty(uint properties, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, long value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetStringProperty(uint properties, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetBooleanProperty(uint properties, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.I1)] bool value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetWindowFullscreen(IntPtr window, [MarshalAs(UnmanagedType.I1)] bool fullscreen);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlGetDisplayBounds(uint display, out SdlRect bounds);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetRenderVSync(IntPtr renderer, int vsync);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlGetWindowPosition(IntPtr window, out int x, out int y);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetWindowTitle(IntPtr window, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] private delegate bool SdlSetClipboardText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr SdlGetClipboardText();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr SdlGetClipboardData([MarshalAs(UnmanagedType.LPUTF8Str)] string mimeType, out nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SdlFree(IntPtr mem);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct SdlFRect(float X, float Y, float W, float H);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlInitSubSystem(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlQuitSubSystem(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlCreateWindow([MarshalAs(UnmanagedType.LPUTF8Str)] string title, int width, int height, ulong flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlDestroyWindow(IntPtr window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlCreateRenderer(
        IntPtr window, [MarshalAs(UnmanagedType.LPUTF8Str)] string? name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlDestroyRenderer(IntPtr renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlDestroyTexture(IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint SdlGetPixelFormatForMasks(int bitsPerPixel, uint redMask, uint greenMask, uint blueMask, uint alphaMask);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlCreateTexture(IntPtr renderer, uint format, int access, int width, int height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlUpdateTexture(IntPtr texture, IntPtr rect, IntPtr pixels, int pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderClear(IntPtr renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderTexture(IntPtr renderer, IntPtr texture, IntPtr sourceRect, IntPtr destinationRect);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlRenderPresent(IntPtr renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlSetRenderDrawColor(IntPtr renderer, byte r, byte g, byte b, byte a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlSetRenderDrawBlendMode(IntPtr renderer, uint blendMode);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderFillRect(IntPtr renderer, ref SdlFRect rect);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderRect(IntPtr renderer, ref SdlFRect rect);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderLine(IntPtr renderer, float x1, float y1, float x2, float y2);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlRenderDebugText(IntPtr renderer, float x, float y, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlSetRenderScale(IntPtr renderer, float scaleX, float scaleY);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlGetRendererName(IntPtr renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlGetRenderOutputSize(IntPtr renderer, out int width, out int height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool SdlSetTextureScaleMode(IntPtr texture, int scaleMode);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SdlPumpEvents();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr SdlGetError();
}
