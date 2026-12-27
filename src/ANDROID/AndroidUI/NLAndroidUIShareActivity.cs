using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Widget;
using Android.Graphics;
using NOVORA.AndroidService;
using NOVORA.Control;
using Uri = Android.Net.Uri;

namespace NOVORA.AndroidUI;

[Activity(Name = "com.linkcontrol.novora.ShareActivity", Label = "Enviar con LINK Control", Exported = true,
    ConfigurationChanges = Android.Content.PM.ConfigChanges.Orientation | Android.Content.PM.ConfigChanges.ScreenSize,
    Theme = "@android:style/Theme.Material.NoActionBar")]
[IntentFilter(new[] { Intent.ActionSend, Intent.ActionSendMultiple }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "*/*")]
public sealed class NLAndroidUIShareActivity : Activity
{
    private readonly List<Uri> _uris = new();
    private NLAndroidServiceControl? _service;
    private Connection? _connection;
    private bool _bound, _destroyed;
    private TextView _status = null!;
    private TextView _selection = null!;
    private TextView _fileProgressLabel = null!;
    private ProgressBar _fileProgressBar = null!;
    private TextView _totalProgressLabel = null!;
    private ProgressBar _totalProgressBar = null!;
    private Button _send = null!, _pick = null!, _stop = null!;
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        NOVORA.Localization.NLLocalization.SetLanguage(NLAndroidUITheme.GetLanguage(this));
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        NLAndroidUIPalette palette = NLAndroidUITheme.Current(this);
        int padding = NLAndroidUIVisual.Dp(this, palette.PagePadding);
        layout.SetPadding(padding, padding, padding, padding);
        layout.SetBackgroundColor(Color.ParseColor(palette.Background));
        _status = new TextView(this) { Text = NOVORA.Localization.NLLocalization.T("Conecta NOVORA con tu PC antes de enviar.", "Connect NOVORA to your PC before sending."), TextSize = 20 };
        _selection = new TextView(this) { TextSize = 16 };
        _fileProgressLabel = new TextView(this) { Text = NOVORA.Localization.NLLocalization.T("Archivo actual: 0%", "Current file: 0%"), TextSize = 13 };
        _fileProgressBar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 100, Progress = 0 };
        _totalProgressLabel = new TextView(this) { Text = NOVORA.Localization.NLLocalization.T("Total de archivos: 0%", "Total files: 0%"), TextSize = 13 };
        _totalProgressBar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = 100, Progress = 0 };
        _pick = new Button(this) { Text = NOVORA.Localization.NLLocalization.T("Elegir archivos", "Pick files") };
        _send = new Button(this) { Text = NOVORA.Localization.NLLocalization.T("Enviar a la PC", "Send to PC"), Enabled = false };
        _stop = new Button(this) { Text = NOVORA.Localization.NLLocalization.T("Cancelar envío", "Cancel transfer"), Enabled = false };
        var open = new Button(this) { Text = NOVORA.Localization.NLLocalization.T("Abrir NOVORA para conectar", "Open NOVORA to connect") };
        _status.SetTextColor(Color.ParseColor(palette.Text));
        _selection.SetTextColor(Color.ParseColor(palette.Muted));
        _fileProgressLabel.SetTextColor(Color.ParseColor(palette.Text));
        _totalProgressLabel.SetTextColor(Color.ParseColor(palette.Text));
        Color accentColor = Color.ParseColor(palette.Accent);
        _fileProgressBar.ProgressTintList = Android.Content.Res.ColorStateList.ValueOf(accentColor);
        _totalProgressBar.ProgressTintList = Android.Content.Res.ColorStateList.ValueOf(accentColor);
        NLAndroidUIVisual.Button(_pick);
        NLAndroidUIVisual.Button(_send, true);
        NLAndroidUIVisual.Button(_stop);
        NLAndroidUIVisual.Button(open);
        foreach (var view in new Android.Views.View[]
        {
            _status, _selection,
            _fileProgressLabel, _fileProgressBar,
            _totalProgressLabel, _totalProgressBar,
            _pick, _send, _stop, open
        }) layout.AddView(view);
        var scroll = new ScrollView(this); scroll.AddView(layout); NLAndroidUILayout.Prepare(scroll, this); SetContentView(scroll);
        _pick.Click += (_, _) =>
        {
            var picker = new Intent(Intent.ActionOpenDocument).SetType("*/*");
            picker.AddCategory(Intent.CategoryOpenable); picker.PutExtra(Intent.ExtraAllowMultiple, true);
            StartActivityForResult(picker, 1);
        };
        _send.Click += (_, _) => SendFilesInBackground();
        _stop.Click += (_, _) => _service?.CancelBackgroundFileTransfer();
        open.Click += (_, _) => StartActivity(new Intent(this, typeof(NLAndroidUIActivity)));
        if (savedInstanceState?.GetStringArray("uris") is { } restored)
            foreach (string uri in restored) AddUri(Uri.Parse(uri));
        else ReadUris(Intent);
        RenderSelection();
        _connection = new Connection(this);
        _bound = BindService(new Intent(this, typeof(NLAndroidServiceControl)), _connection, Bind.AutoCreate);
    }
    private void AddUri(Uri? uri)
    {
        if (uri?.Scheme == "content" && _uris.Count < 100 && !_uris.Any(x => x.ToString() == uri.ToString())) _uris.Add(uri);
    }
    private void ReadUris(Intent? intent)
    {
        if (intent?.ClipData is { } clip) for (int i = 0; i < clip.ItemCount; i++) AddUri(clip.GetItemAt(i)?.Uri);
#pragma warning disable CS0618, CA1422 // Compatibility accessor supports Android 8; validate content URIs below.
        if (intent?.Action == Intent.ActionSend) AddUri(intent.GetParcelableExtra(Intent.ExtraStream) as Uri);
        if (intent?.Action == Intent.ActionSendMultiple && intent.GetParcelableArrayListExtra(Intent.ExtraStream) is { } items)
            foreach (var item in items) AddUri(item as Uri);
#pragma warning restore CS0618, CA1422
        AddUri(intent?.Data);
    }
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != 1 || resultCode != Result.Ok || data is null) return;
        _uris.Clear(); ReadUris(data); RenderSelection(); UpdateSession();
    }
    private void RenderSelection()
    {
        _selection.Text = _uris.Count == 0 ? "Selecciona uno o varios archivos (máximo 100)." : $"{_uris.Count} archivo(s) seleccionado(s). Máximo 2 GiB por archivo.";
    }
    private void Changed(object? sender, NLControlSessionState args) => RunOnUiThread(UpdateSession);
    private void ServiceChanged(object? sender, EventArgs args) => RunOnUiThread(UpdateSession);
    private void UpdateSession()
    {
        if (_destroyed) return;
        var state = _service?.Session.Current;
        bool connected = state?.Phase == NLControlSessionPhase.Connected;
        bool sending = _service?.TransferInProgress == true;
        _status.Text = sending || !string.IsNullOrWhiteSpace(_service?.FileTransferMessage)
            ? _service!.FileTransferMessage
            : connected ? $"Enviar a {state!.Snapshot?.PcName ?? "PC vinculada"} · {NLAndroidRouteLabel.Display(state.Transport, this)}"
            : "Conecta NOVORA con tu PC antes de enviar.";
        _send.Enabled = connected && state?.Busy == false && !sending && _uris.Count > 0;
        _pick.Enabled = !sending;
        _stop.Enabled = sending;
        int filePct = _service?.FileProgressPercent ?? 0;
        int totalPct = _service?.TotalProgressPercent ?? 0;
        string currentName = _service?.CurrentTransferFileName ?? "";
        int doneCount = _service?.FileTransferCompleted ?? 0;
        int totalCount = _service?.FileTransferTotal ?? 0;
        _fileProgressBar.Progress = Math.Clamp(filePct, 0, 100);
        _totalProgressBar.Progress = Math.Clamp(totalPct, 0, 100);
        _fileProgressLabel.Text = string.IsNullOrWhiteSpace(currentName)
            ? $"Archivo actual: {filePct}%"
            : $"Archivo actual ({currentName}): {filePct}%";
        _totalProgressLabel.Text = totalCount > 0
            ? $"Total ({doneCount}/{totalCount} archivos): {totalPct}%"
            : $"Total de archivos: {totalPct}%";
    }
    private void SendFilesInBackground()
    {
        if (_service?.Session.Current.Phase != NLControlSessionPhase.Connected ||
            _service.TransferInProgress || _uris.Count == 0) return;
        try
        {
            var clip = ClipData.NewRawUri("Archivos LINK Control", _uris[0]);
            for (int i = 1; i < _uris.Count; i++) clip!.AddItem(new ClipData.Item(_uris[i]));
            var intent = new Intent(this, typeof(NLAndroidServiceControl))
                .SetAction(NLAndroidServiceControl.SendFilesAction)
                .AddFlags(ActivityFlags.GrantReadUriPermission);
            intent.ClipData = clip;
            StartService(intent);
            _status.Text = "Envío iniciado en segundo plano. Puedes salir de esta pantalla.";
            _send.Enabled = false;
        }
        catch (Exception ex) { _status.Text = "No se pudo iniciar el envío: " + ex.Message; }
    }
    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutStringArray("uris", _uris.Select(x => x.ToString()!).ToArray());
        base.OnSaveInstanceState(outState);
    }
    protected override void OnDestroy()
    {
        _destroyed = true;
        if (_service is { } service) { service.Session.Changed -= Changed; service.StatusChanged -= ServiceChanged; }
        if (_bound && _connection is { } connection) UnbindService(connection);
        _service = null; base.OnDestroy();
    }
    private sealed class Connection(NLAndroidUIShareActivity owner) : Java.Lang.Object, IServiceConnection
    {
        public void OnServiceConnected(ComponentName? name, IBinder? binder)
        {
            if (owner._destroyed || binder is not NLAndroidServiceControl.NLAndroidServiceBinder service) return;
            owner._service = service.Owner;
            owner._service.Session.Changed += owner.Changed;
            owner._service.StatusChanged += owner.ServiceChanged;
            owner.UpdateSession();
        }
        public void OnServiceDisconnected(ComponentName? name) { owner._service = null; owner.UpdateSession(); }
    }
}
