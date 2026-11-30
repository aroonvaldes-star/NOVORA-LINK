using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NOVORA.Streaming;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfColor = System.Windows.Media.Color;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace NOVORA;

// Streaming page (LIVE / REC): RTMP (ffmpeg) or OBS WebSocket + integrated monitor & live chat.
public partial class NLUIWindowMain
{
    private readonly NLStreamingService _streaming14 = new();
    private string _streamPreviewMode14 = "AUTO";
    private bool _streamPreviewMuted14;
    private bool _streamPreviewPortrait14;
    private string _streamChatFilter14 = "Todos";
    private readonly List<(string Plat, WpfColor BadgeColor, string User, string Time, string Text)> _streamChatItems14 = new();

    private void InitializeStreaming14()
    {
        _streaming14.StatusChanged += message => Dispatcher.BeginInvoke(new Action(() =>
        {
            ShowTopMessage14("Streaming: " + message);
            UpdateStreamingState14();
        }));
        _streaming14.MonitorChanged += sample => Dispatcher.BeginInvoke(new Action(() =>
            UpdateStreamingMonitor14(sample)));
        UpdateStreamingPanels14();
        UpdateStreamingState14();
        RenderStreamChat14();
    }

    private void StreamModeSelector14_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateStreamingPanels14();

    private void UpdateStreamingPanels14()
    {
        bool obs = StreamModeSelector14.SelectedIndex == 1;
        StreamRtmpPanel14.Visibility = obs ? Visibility.Collapsed : Visibility.Visible;
        StreamObsPanel14.Visibility = obs ? Visibility.Visible : Visibility.Collapsed;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingState14()
    {
        bool live = _streaming14.IsLive;
        StreamStateText14.Text = live ? "En vivo" : "Detenido";
        StreamStateText14.Foreground = live
            ? new SolidColorBrush(WpfColor.FromRgb(0x22, 0xc5, 0x5e))
            : new SolidColorBrush(WpfColor.FromRgb(0xa8, 0xb7, 0xca));
        StreamStartButton14.IsEnabled = !live;
        StreamStopButton14.IsEnabled = live;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingMonitor14(NLStreamMonitorSample sample)
    {
        bool live = _streaming14.IsLive;
        StreamMonitorFps14.Text = sample.Fps.HasValue ? sample.Fps.Value.ToString("0.0", CultureInfo.InvariantCulture) : "—";
        StreamMonitorBitrate14.Text = sample.BitrateKbps.HasValue ? $"{sample.BitrateKbps.Value:0} kbps" : "—";
        StreamMonitorDuration14.Text = sample.Duration.HasValue ? sample.Duration.Value.ToString(@"hh\:mm\:ss") : "—";
        StreamMonitorHealth14.Text = live ? "Óptima" : "En espera";
        StreamMonitorDetail14.Text = string.IsNullOrWhiteSpace(sample.Detail)
            ? (live ? "Señal activa reportada por el codificador." : "Inicia la transmisión para ver métricas en vivo.")
            : sample.Detail;
        UpdateStreamingPreview14();
    }

    private void UpdateStreamingPreview14()
    {
        if (StreamPreviewBadge14 == null) return;
        bool live = _streaming14.IsLive;
        string aspect = _streamPreviewPortrait14 ? "9:16" : "16:9";
        StreamPreviewBadge14.Text = live ? "● EN VIVO" : "STANDBY · SIN SEÑAL";
        StreamPreviewBadge14.Foreground = live
            ? new SolidColorBrush(WpfColor.FromRgb(0xF8, 0x71, 0x71))
            : new SolidColorBrush(WpfColor.FromRgb(0xCB, 0xD5, 0xE1));
        StreamPreviewTitle14.Text = live ? $"Monitor activo ({_streamPreviewMode14})" : "Ventana de monitoreo integrada";
        StreamPreviewSub14.Text = live
            ? $"FPS: {StreamMonitorFps14.Text} · Bitrate: {StreamMonitorBitrate14.Text} · {(_streamPreviewMuted14 ? "Audio silenciado" : "Audio monitoreado")}"
            : "Inicia LIVE o REC MKV para supervisar la señal en tiempo real.";
        StreamPreviewMeta14.Text = $"{aspect} · {(StreamModeSelector14.SelectedIndex == 1 ? "OBS WebSocket" : "RTMP directo")} · {_streamPreviewMode14}";
    }

    private void StreamPreviewMode14_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string mode })
        {
            _streamPreviewMode14 = mode;
            UpdateStreamingPreview14();
        }
    }

    private void StreamPreviewMute14_Click(object sender, RoutedEventArgs e)
    {
        _streamPreviewMuted14 = !_streamPreviewMuted14;
        StreamPreviewMute14.Content = _streamPreviewMuted14 ? "Mute" : "Audio ON";
        UpdateStreamingPreview14();
    }

    private void StreamPreviewAspect14_Click(object sender, RoutedEventArgs e)
    {
        _streamPreviewPortrait14 = !_streamPreviewPortrait14;
        StreamPreviewAspect14.Content = _streamPreviewPortrait14 ? "9:16" : "16:9";
        UpdateStreamingPreview14();
    }

    private void StreamChatFilter14_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string filter })
        {
            _streamChatFilter14 = filter;
            RenderStreamChat14();
        }
    }

    private void StreamChatClear14_Click(object sender, RoutedEventArgs e)
    {
        _streamChatItems14.Clear();
        RenderStreamChat14();
    }

    private void StreamChatSend14_Click(object sender, RoutedEventArgs e) => SendStreamChatMessage14();

    private void StreamChatInput14_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendStreamChatMessage14();
        }
    }

    private void SendStreamChatMessage14()
    {
        string text = (StreamChatInput14.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return;
        _streamChatItems14.Add(("HOST", WpfColor.FromRgb(0x0E, 0x74, 0x90), "NOVORA", DateTime.Now.ToString("HH:mm"), text));
        StreamChatInput14.Text = string.Empty;
        RenderStreamChat14();
    }

    private void RenderStreamChat14()
    {
        if (StreamChatList14 == null) return;
        StreamChatList14.Children.Clear();
        var filtered = _streamChatFilter14 == "Todos"
            ? _streamChatItems14
            : _streamChatItems14.Where(m => m.Plat == _streamChatFilter14).ToList();
        StreamChatCount14.Text = $"{filtered.Count} msgs";
        if (filtered.Count == 0)
        {
            StreamChatList14.Children.Add(new TextBlock
            {
                Text = "Sin comentarios todavía. Los mensajes del live aparecerán aquí.",
                Style = (Style)FindResource("NvCaptionStyle")
            });
            return;
        }
        foreach (var item in filtered)
        {
            var row = new StackPanel { Orientation = WpfOrientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(new Border
            {
                Background = new SolidColorBrush(item.BadgeColor),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 0, 6, 0),
                Child = new TextBlock { Text = item.Plat, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = WpfBrushes.White }
            });
            row.Children.Add(new TextBlock
            {
                Text = $"{item.Time} {item.User}: ",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = (WpfBrush)FindResource("TextBrush")
            });
            row.Children.Add(new TextBlock
            {
                Text = item.Text,
                FontSize = 12,
                Foreground = (WpfBrush)FindResource("TextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            StreamChatList14.Children.Add(row);
        }
        StreamChatScroll14.ScrollToEnd();
    }

    private NLStreamSettings ReadStreamingSettings14() => new()
    {
        Mode = StreamModeSelector14.SelectedIndex == 1 ? NLStreamMode.ObsWebSocket : NLStreamMode.Rtmp,
        RtmpUrl = StreamRtmpUrl14.Text.Trim(),
        RtmpKey = StreamRtmpKey14.Password.Trim(),
        BitrateKbps = ParsePositive14(StreamBitrate14.Text, 4500),
        Fps = ParsePositive14(StreamFps14.Text, 30),
        ObsHost = string.IsNullOrWhiteSpace(StreamObsHost14.Text) ? "127.0.0.1" : StreamObsHost14.Text.Trim(),
        ObsPort = ParsePositive14(StreamObsPort14.Text, 4455),
        ObsPassword = StreamObsPassword14.Password
    };

    private static int ParsePositive14(string? text, int fallback) =>
        int.TryParse(text, out int value) && value > 0 ? value : fallback;

    private async void StreamStartButton14_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _streaming14.StartAsync(ReadStreamingSettings14());
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: " + ex.Message, NLUIMessageKind14.Warning);
        }
        UpdateStreamingState14();
    }

    private async void StreamStopButton14_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await _streaming14.StopAsync(ReadStreamingSettings14());
        }
        catch (Exception ex)
        {
            ShowTopMessage14("Streaming: " + ex.Message, NLUIMessageKind14.Warning);
        }
        UpdateStreamingState14();
    }
}
