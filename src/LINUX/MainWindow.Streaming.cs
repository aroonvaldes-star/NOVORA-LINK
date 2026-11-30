using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NOVORA.Streaming;
using AvaloniaControl = Avalonia.Controls.Control;

namespace NOVORA.Linux;

public sealed partial class MainWindow
{
    private readonly NLStreamingService _streaming = new();
    private readonly ComboBox _streamModeSelector = new();
    private readonly StackPanel _streamRtmpPanel = new() { Spacing = 8 };
    private readonly StackPanel _streamObsPanel = new() { Spacing = 8 };
    private readonly TextBox _streamRtmpUrl = StreamField("rtmp://servidor/live", "");
    private readonly TextBox _streamRtmpKey = StreamField("Clave de transmisión", "", password: true);
    private readonly TextBox _streamBitrate = StreamField("4500", "4500");
    private readonly TextBox _streamFps = StreamField("30", "30");
    private readonly TextBox _streamObsHost = StreamField("127.0.0.1", "127.0.0.1");
    private readonly TextBox _streamObsPort = StreamField("4455", "4455");
    private readonly TextBox _streamObsPassword = StreamField("Contraseña de WebSocket", "", password: true);
    private readonly TextBox _streamObsScene = StreamField("Escena de OBS (opcional)", "");
    private readonly TextBlock _streamState = new() { Text = "Detenido", FontSize = 18, FontWeight = FontWeight.Bold };
    private readonly Button _streamStartButton = new() { Content = "INICIAR TRANSMISIÓN" };
    private readonly Button _streamStopButton = new() { Content = "DETENER" };

    private readonly ComboBox _streamEncoder = new()
    {
        ItemsSource = new[]
        {
            "Automático (libx264)", "libx264 (CPU)", "NVENC (NVIDIA)", "QSV (Intel)", "AMF (AMD)"
        },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamPreset = new()
    {
        ItemsSource = new[]
        {
            "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"
        },
        SelectedIndex = 2,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamTune = new()
    {
        ItemsSource = new[]
        {
            "zerolatency", "film", "animation", "grain", "stillimage", "fastdecode", "none"
        },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly ComboBox _streamPixelFormat = new()
    {
        ItemsSource = new[] { "yuv420p", "nv12", "yuv422p" },
        SelectedIndex = 0,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    private readonly TextBox _streamKeyframe = StreamField("2", "2");
    private readonly TextBox _streamAudioDevice = StreamField("default", "");
    private readonly TextBox _streamAudioBitrate = StreamField("160", "160");
    private readonly TextBox _streamVideoFilter = StreamField("scale=1280:720,fps=30", "");
    private readonly CheckBox _streamAudioEnabled = new() { Content = "Incluir audio en RTMP" };
    private readonly Expander _streamAdvanced = new() { Header = "Opciones avanzadas", IsExpanded = false };

    private readonly TextBlock _streamMonitorState = new()
    {
        Text = "Sin muestras · Detenido",
        FontSize = 16,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush("#a8b7ca")
    };
    private readonly TextBlock _streamMonitorFps = MonitorValue("—");
    private readonly TextBlock _streamMonitorBitrate = MonitorValue("—");
    private readonly TextBlock _streamMonitorDuration = MonitorValue("—");
    private readonly TextBlock _streamMonitorHealth = MonitorValue("—");
    private readonly TextBlock _streamMonitorHealthLabel = Caption("VELOCIDAD ffmpeg");
    private readonly TextBlock _streamMonitorDetail = new()
    {
        Text = "Inicia la transmisión para ver métricas en vivo.",
        TextWrapping = TextWrapping.Wrap
    };
    private readonly TextBlock _streamPreviewBadge = new()
    {
        Text = "STANDBY · SIN SEÑAL",
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        Foreground = Brush("#E2E8F0")
    };
    private readonly TextBlock _streamPreviewTitle = new()
    {
        Text = "Ventana de monitoreo integrada",
        FontSize = 14,
        FontWeight = FontWeight.Bold,
        Foreground = Brush("#F1F5F9"),
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _streamPreviewSub = new()
    {
        Text = "Inicia LIVE o REC MKV para supervisar la señal en tiempo real.",
        FontSize = 12,
        Foreground = Brush("#94A3B8"),
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _streamPreviewMeta = new()
    {
        Text = "16:9 · VisionEngine Ready",
        FontSize = 11,
        Foreground = Brush("#94A3B8")
    };
    private readonly Border _streamPreviewViewport = new()
    {
        CornerRadius = new CornerRadius(10),
        Background = Brush("#070D17"),
        BorderBrush = Brush("#1E3A5F"),
        BorderThickness = new Thickness(1),
        MinHeight = 230,
        Padding = new Thickness(14)
    };
    private readonly Button _streamPreviewRecButton = new() { Content = "● Grabar MKV" };
    private readonly Button _streamPreviewMuteButton = new() { Content = "🔊 Audio" };
    private readonly Button _streamPreviewAspectButton = new() { Content = "16:9" };
    private readonly StackPanel _streamChatList = new() { Spacing = 6 };
    private readonly ScrollViewer _streamChatScroll = new() { MaxHeight = 96 };
    private readonly TextBox _streamChatInput = StreamField("Responder al chat del live...", "");
    private readonly TextBlock _streamChatCount = new() { Text = "0 msgs", FontSize = 11, Foreground = Brush("#94A3B8"), VerticalAlignment = VerticalAlignment.Center };
    private string _streamViewMode = "AUTO";
    private bool _streamPreviewMuted;
    private bool _streamPreviewPortrait;
    private string _streamChatFilter = "Todos";
    private readonly List<(string Plat, string Color, string User, string Time, string Text)> _streamChatItems = new();

    private AvaloniaControl BuildStreamingPage()
    {
        var content = PageContent();

        _streamModeSelector.ItemsSource = new[] { "RTMP", "OBS WebSocket" };
        _streamModeSelector.SelectedIndex = 0;
        _streamModeSelector.HorizontalAlignment = HorizontalAlignment.Stretch;
        StyleSelector(_streamModeSelector);
        _streamModeSelector.SelectionChanged += (_, _) => UpdateStreamingPanels();

        _streamRtmpPanel.Children.Add(Caption("URL del servidor"));
        _streamRtmpPanel.Children.Add(_streamRtmpUrl);
        _streamRtmpPanel.Children.Add(Caption("Clave de transmisión"));
        _streamRtmpPanel.Children.Add(_streamRtmpKey);
        _streamRtmpPanel.Children.Add(Caption("Bitrate (kbps) y FPS"));
        _streamRtmpPanel.Children.Add(TwoColumns(_streamBitrate, _streamFps));

        _streamObsPanel.Children.Add(Caption("Host y puerto de OBS WebSocket"));
        _streamObsPanel.Children.Add(TwoColumns(_streamObsHost, _streamObsPort));
        _streamObsPanel.Children.Add(Caption("Contraseña de WebSocket"));
        _streamObsPanel.Children.Add(_streamObsPassword);
        _streamObsPanel.Children.Add(Caption("Escena de OBS (opcional)"));
        _streamObsPanel.Children.Add(_streamObsScene);

        var advanced = new StackPanel { Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        advanced.Children.Add(Caption("Codificador de video (RTMP)"));
        StyleSelector(_streamEncoder);
        advanced.Children.Add(_streamEncoder);
        advanced.Children.Add(TwoColumns(_streamPreset, _streamTune));
        advanced.Children.Add(Caption("Intervalo de keyframe (segundos)"));
        advanced.Children.Add(_streamKeyframe);
        advanced.Children.Add(_streamAudioEnabled);
        advanced.Children.Add(TwoColumns(_streamAudioBitrate, _streamPixelFormat));
        advanced.Children.Add(Caption("Dispositivo de audio (opcional en Linux)"));
        advanced.Children.Add(_streamAudioDevice);
        advanced.Children.Add(Caption("Filtro de video de ffmpeg (opcional)"));
        advanced.Children.Add(_streamVideoFilter);
        _streamAdvanced.Content = advanced;

        StylePrimaryButton(_streamStartButton);
        _streamStartButton.Click += (_, _) => _ = StartStreamingAsync();
        StyleFlatButton(_streamStopButton);
        _streamStopButton.Click += (_, _) => _ = StopStreamingAsync();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        buttons.Children.Add(_streamStartButton);
        buttons.Children.Add(_streamStopButton);

        var ctrlCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("EMISIÓN", "BlueBrush", 11, true),
                SectionTitle("Control de transmisión"),
                _streamState,
                buttons
            }
        });

        var monitor = new StackPanel { Spacing = 8 };
        monitor.Children.Add(Label("MONITOR VERIFICABLE", "BlueBrush", 11, true));
        monitor.Children.Add(SectionTitle("Salud del codificador (4 señales)"));
        monitor.Children.Add(_streamMonitorState);
        monitor.Children.Add(new WrapPanel
        {
            Children =
            {
                StreamMetric("FPS", _streamMonitorFps),
                StreamMetric("BITRATE", _streamMonitorBitrate),
                StreamMetric("DURACIÓN", _streamMonitorDuration),
                StreamMetric(_streamMonitorHealthLabel, _streamMonitorHealth)
            }
        });
        monitor.Children.Add(_streamMonitorDetail);
        var refreshMonitor = new Button { Content = "Actualizar" };
        StyleFlatButton(refreshMonitor);
        refreshMonitor.Click += (_, _) => _ = RefreshStreamMonitorAsync();
        monitor.Children.Add(refreshMonitor);
        var monitorCard = Card(monitor);

        var configCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("DESTINO", "BlueBrush", 11, true),
                SectionTitle("Configuración RTMP / OBS WebSocket v5"),
                _streamModeSelector,
                _streamRtmpPanel,
                _streamObsPanel,
                _streamAdvanced
            }
        });

        // Columna derecha: PANTALLA DE STREAM (monitor integrado Live / Rec) + CHAT EN VIVO
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (string m in new[] { "AUTO", "LIVE", "REC" })
        {
            var mb = new Button { Content = m, Padding = new Thickness(10, 4), FontSize = 11, FontWeight = FontWeight.Bold };
            StyleFlatButton(mb);
            string captured = m;
            mb.Click += (_, _) => { _streamViewMode = captured; UpdateStreamingPreview(); };
            modeRow.Children.Add(mb);
        }

        var previewOverlay = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        previewOverlay.Children.Add(new Border
        {
            Background = Brush("#1E293B"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _streamPreviewBadge
        });
        var centerInfo = new StackPanel
        {
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _streamPreviewTitle, _streamPreviewSub }
        };
        Grid.SetRow(centerInfo, 1);
        previewOverlay.Children.Add(centerInfo);
        Grid.SetRow(_streamPreviewMeta, 2);
        previewOverlay.Children.Add(_streamPreviewMeta);
        _streamPreviewViewport.Child = previewOverlay;

        StyleFlatButton(_streamPreviewRecButton);
        _streamPreviewRecButton.Click += async (_, _) =>
        {
            try
            {
                if (_host.VisionRecording && _host.VisionRuntime is { } runtime)
                    await runtime.StopRecordingAsync();
                else
                    _host.StartVisionRecording();
            }
            catch (Exception ex) { SetMessage(ex.Message, "DangerForegroundBrush"); }
            UpdateStreamingPreview();
        };
        StyleFlatButton(_streamPreviewMuteButton);
        _streamPreviewMuteButton.Click += (_, _) =>
        {
            _streamPreviewMuted = !_streamPreviewMuted;
            _streamPreviewMuteButton.Content = _streamPreviewMuted ? "🔇 Mute" : "🔊 Audio";
            UpdateStreamingPreview();
        };
        StyleFlatButton(_streamPreviewAspectButton);
        _streamPreviewAspectButton.Click += (_, _) =>
        {
            _streamPreviewPortrait = !_streamPreviewPortrait;
            _streamPreviewAspectButton.Content = _streamPreviewPortrait ? "9:16" : "16:9";
            UpdateStreamingPreview();
        };
        var previewControls = new WrapPanel { ItemHeight = 36 };
        foreach (var b in new[] { _streamPreviewRecButton, _streamPreviewMuteButton, _streamPreviewAspectButton })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            previewControls.Children.Add(b);
        }

        var previewCard = Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Label("PANTALLA DE STREAM", "BlueBrush", 11, true),
                modeRow,
                _streamPreviewViewport,
                previewControls
            }
        });

        var chatHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (string p in new[] { "Todos", "TW", "YT", "KK" })
        {
            var fb = new Button { Content = p, Padding = new Thickness(8, 3), FontSize = 11, FontWeight = FontWeight.Bold };
            StyleFlatButton(fb);
            string captured = p;
            fb.Click += (_, _) => { _streamChatFilter = captured; RenderStreamChat(); };
            filterRow.Children.Add(fb);
        }
        chatHeader.Children.Add(filterRow);
        var clearChat = new Button { Content = "Limpiar", Padding = new Thickness(8, 3), FontSize = 11 };
        StyleFlatButton(clearChat);
        clearChat.Click += (_, _) => { _streamChatItems.Clear(); RenderStreamChat(); };
        var chatRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _streamChatCount, clearChat } };
        Grid.SetColumn(chatRight, 1);
        chatHeader.Children.Add(chatRight);

        _streamChatScroll.Content = _streamChatList;
        var sendChat = new Button { Content = "Enviar", Padding = new Thickness(12, 6) };
        StylePrimaryButton(sendChat);
        sendChat.Click += (_, _) => SendStreamChatMessage();
        var chatInputRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        chatInputRow.Children.Add(_streamChatInput);
        Grid.SetColumn(sendChat, 2);
        chatInputRow.Children.Add(sendChat);

        var chatCard = Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("CHAT EN VIVO", "BlueBrush", 11, true),
                chatHeader,
                _streamChatScroll,
                chatInputRow
            }
        });

        var leftCol = new StackPanel { Spacing = 0, Children = { ctrlCard, monitorCard, configCard } };
        var rightCol = new StackPanel { Spacing = 0, Children = { previewCard, chatCard } };
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        mainGrid.Children.Add(leftCol);
        Grid.SetColumn(rightCol, 2);
        mainGrid.Children.Add(rightCol);
        content.Children.Add(mainGrid);

        _streaming.StatusChanged += message => Dispatcher.UIThread.Post(() =>
        {
            SetMessage("Streaming: " + message);
            UpdateStreamingState();
        });
        _streaming.MonitorChanged += sample => Dispatcher.UIThread.Post(() =>
            UpdateStreamingMonitor(sample));

        UpdateStreamingPanels();
        UpdateStreamingState();
        UpdateStreamingMonitor(_streaming.LastSample ?? IdleStreamSample(NLStreamMode.Rtmp));
        RenderStreamChat();
        return ScrollPage(content);
    }

    private void UpdateStreamingPreview()
    {
        bool live = _streaming.IsLive;
        bool rec = _host.VisionRecording;
        string aspect = _streamPreviewPortrait ? "9:16" : "16:9";
        _streamPreviewRecButton.Content = rec ? "■ Detener Rec" : "● Grabar MKV";
        if (live && rec)
        {
            _streamPreviewBadge.Text = "● LIVE + REC MKV";
            _streamPreviewBadge.Foreground = Brush("#2ED192");
        }
        else if (live)
        {
            _streamPreviewBadge.Text = "● EN VIVO";
            _streamPreviewBadge.Foreground = Brush("#F87171");
        }
        else if (rec)
        {
            _streamPreviewBadge.Text = "● GRABANDO MKV";
            _streamPreviewBadge.Foreground = Brush("#FBBF24");
        }
        else
        {
            _streamPreviewBadge.Text = "STANDBY · SIN SEÑAL";
            _streamPreviewBadge.Foreground = Brush("#CBD5E1");
        }
        _streamPreviewTitle.Text = (live || rec) ? $"Monitor activo ({_streamViewMode})" : "Ventana de monitoreo integrada";
        _streamPreviewSub.Text = (live || rec)
            ? $"FPS: {_streamMonitorFps.Text} · Bitrate: {_streamMonitorBitrate.Text} · {(_streamPreviewMuted ? "Audio silenciado" : "Audio monitoreado")}"
            : "Inicia LIVE o REC MKV para supervisar la señal en tiempo real.";
        _streamPreviewMeta.Text = $"{aspect} · {(_streamModeSelector.SelectedIndex == 1 ? "OBS WebSocket" : "RTMP directo")} · {_streamViewMode}";
    }

    private void SendStreamChatMessage()
    {
        string text = (_streamChatInput.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return;
        _streamChatItems.Add(("HOST", "#0E7490", "NOVORA", DateTime.Now.ToString("HH:mm"), text));
        _streamChatInput.Text = string.Empty;
        RenderStreamChat();
    }

    private void RenderStreamChat()
    {
        _streamChatList.Children.Clear();
        var filtered = _streamChatFilter == "Todos"
            ? _streamChatItems
            : _streamChatItems.Where(m => m.Plat == _streamChatFilter).ToList();
        _streamChatCount.Text = $"{filtered.Count} msgs";
        if (filtered.Count == 0)
        {
            _streamChatList.Children.Add(Caption("Sin comentarios todavía. Los mensajes del live aparecerán aquí."));
            return;
        }
        foreach (var item in filtered)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new Border
            {
                Background = Brush(item.Color),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                Child = new TextBlock { Text = item.Plat, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
            });
            row.Children.Add(new TextBlock { Text = $"{item.Time} {item.User}:", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brush("TextBrush") });
            row.Children.Add(new TextBlock { Text = item.Text, FontSize = 12, Foreground = Brush("TextBrush"), TextWrapping = TextWrapping.Wrap });
            _streamChatList.Children.Add(row);
        }
        _streamChatScroll.ScrollToEnd();
    }

    private static TextBox StreamField(string watermark, string text, bool password = false) => new()
    {
        Watermark = watermark,
        Text = text,
        PasswordChar = password ? '•' : '\0',
        Foreground = Brush("#dbe5f1"),
        Background = Brush("#1b2a3e"),
        BorderBrush = Brush("#34475f"),
        MinHeight = 38
    };

    private static TextBlock MonitorValue(string text) => new()
    {
        Text = text,
        FontWeight = FontWeight.SemiBold,
        Foreground = Brush("#dbe5f1"),
        Margin = new Thickness(0, 0, 18, 8)
    };

    private static StackPanel StreamMetric(string label, TextBlock value) =>
        StreamMetric(Caption(label), value);

    private static StackPanel StreamMetric(TextBlock label, TextBlock value) => new()
    {
        Children = { label, value }
    };

    private static Grid TwoColumns(AvaloniaControl left, AvaloniaControl right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        grid.Children.Add(left);
        grid.Children.Add(right);
        Grid.SetColumn(right, 2);
        return grid;
    }

    private void UpdateStreamingPanels()
    {
        bool obs = _streamModeSelector.SelectedIndex == 1;
        _streamRtmpPanel.IsVisible = !obs;
        _streamObsPanel.IsVisible = obs;
        _streamAdvanced.IsVisible = !obs;
    }

    private void UpdateStreamingState()
    {
        _streamState.Text = _streaming.IsLive ? "En vivo" : "Detenido";
        _streamState.Foreground = Brush(_streaming.IsLive ? "#22c55e" : "#a8b7ca");
        _streamStartButton.IsEnabled = !_streaming.IsLive;
        _streamStopButton.IsEnabled = _streaming.IsLive;
        UpdateStreamingPreview();
    }

    private void UpdateStreamingMonitor(NLStreamMonitorSample sample)
    {
        _streamMonitorState.Text = $"{sample.ModeLabel} · {sample.StateLabel}";
        _streamMonitorState.Foreground = Brush(sample.IsActive ? "#22c55e" : "#a8b7ca");
        _streamMonitorFps.Text = sample.FpsLabel;
        _streamMonitorBitrate.Text = sample.BitrateLabel;
        _streamMonitorDuration.Text = sample.DurationLabel;
        _streamMonitorHealthLabel.Text = sample.HealthCaption;
        _streamMonitorHealth.Text = sample.HealthLabel;
        _streamMonitorDetail.Text = sample.Detail;
    }

    private static NLStreamMonitorSample IdleStreamSample(NLStreamMode mode) => new(
        DateTimeOffset.UtcNow, mode, NLStreamMonitorState.Idle,
        null, null, null, null, null, null,
        "Inicia la transmisión para ver respuestas reales.");

    private NLStreamSettings ReadStreamingSettings() => new()
    {
        Mode = _streamModeSelector.SelectedIndex == 1 ? NLStreamMode.ObsWebSocket : NLStreamMode.Rtmp,
        RtmpUrl = _streamRtmpUrl.Text?.Trim() ?? "",
        RtmpKey = _streamRtmpKey.Text?.Trim() ?? "",
        BitrateKbps = ParsePositive(_streamBitrate.Text, 4500),
        Fps = ParsePositive(_streamFps.Text, 30),
        ObsHost = _streamObsHost.Text?.Trim() is { Length: > 0 } host ? host : "127.0.0.1",
        ObsPort = ParsePositive(_streamObsPort.Text, 4455),
        ObsPassword = _streamObsPassword.Text ?? "",
        ObsScene = _streamObsScene.Text?.Trim() ?? "",
        Encoder = (_streamEncoder.SelectedItem as string) switch
        {
            "libx264 (CPU)" => "libx264",
            "NVENC (NVIDIA)" => "h264_nvenc",
            "QSV (Intel)" => "h264_qsv",
            "AMF (AMD)" => "h264_amf",
            _ => "auto"
        },
        Preset = _streamPreset.SelectedItem as string ?? "veryfast",
        Tune = _streamTune.SelectedItem as string ?? "zerolatency",
        KeyframeSeconds = ParsePositive(_streamKeyframe.Text, 2),
        AudioEnabled = _streamAudioEnabled.IsChecked == true,
        AudioBitrateKbps = ParsePositive(_streamAudioBitrate.Text, 160),
        AudioDevice = _streamAudioDevice.Text?.Trim() ?? "",
        VideoFilter = _streamVideoFilter.Text?.Trim() ?? "",
        PixelFormat = _streamPixelFormat.SelectedItem as string ?? "yuv420p",
        LowLatency = !string.Equals(_streamTune.SelectedItem as string, "none", StringComparison.OrdinalIgnoreCase)
    };

    private static int ParsePositive(string? text, int fallback) =>
        int.TryParse(text, out int value) && value > 0 ? value : fallback;

    private async Task StartStreamingAsync()
    {
        try
        {
            await _streaming.StartAsync(ReadStreamingSettings());
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: " + ex.Message, "#fbbf24");
        }
        UpdateStreamingState();
    }

    private async Task StopStreamingAsync()
    {
        try
        {
            await _streaming.StopAsync(ReadStreamingSettings());
        }
        catch (Exception ex)
        {
            SetMessage("Streaming: " + ex.Message, "#fbbf24");
        }
        UpdateStreamingState();
    }

    private async Task RefreshStreamMonitorAsync()
    {
        try
        {
            await _streaming.RefreshMonitorAsync();
        }
        catch (Exception ex)
        {
            SetMessage("Monitor de streaming: " + ex.Message, "#fbbf24");
        }
    }
}
