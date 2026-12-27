using System.Drawing;
using Forms = System.Windows.Forms;

namespace NOVORA.Service;

public sealed class NLServiceTray :
    IDisposable
{
    private readonly Forms.NotifyIcon _notifyIconNV;
    private readonly Forms.ContextMenuStrip _menuNV;

    private Icon? _ownedIconNV;
    private bool _disposedNV;

    public event EventHandler? OpenRequestedNV;
    public event EventHandler? SettingsRequestedNV;
    public event EventHandler? ExitRequestedNV;

    public NLServiceTray()
    {
        _menuNV =
            new Forms.ContextMenuStrip();

        var openItem =
            new Forms.ToolStripMenuItem(
                "Abrir NOVORA");

        var devicesItem =
            new Forms.ToolStripMenuItem(
                "Dispositivos");

        var settingsItem =
            new Forms.ToolStripMenuItem(
                "Ajustes");

        var exitItem =
            new Forms.ToolStripMenuItem(
                "Salir de NOVORA");

        openItem.Click +=
            (_, _) =>
                OpenRequestedNV?.Invoke(
                    this,
                    EventArgs.Empty);

        devicesItem.Click +=
            (_, _) =>
                OpenRequestedNV?.Invoke(
                    this,
                    EventArgs.Empty);

        settingsItem.Click +=
            (_, _) =>
                SettingsRequestedNV?.Invoke(
                    this,
                    EventArgs.Empty);

        exitItem.Click +=
            (_, _) =>
                ExitRequestedNV?.Invoke(
                    this,
                    EventArgs.Empty);

        _menuNV.Items.Add(
            openItem);

        _menuNV.Items.Add(
            devicesItem);

        _menuNV.Items.Add(
            settingsItem);

        _menuNV.Items.Add(
            new Forms.ToolStripSeparator());

        _menuNV.Items.Add(
            exitItem);

        Icon icon = LoadThemeIcon(NLServiceTheme.CurrentTheme);

        _notifyIconNV =
            new Forms.NotifyIcon
            {
                Text =
                    "NOVORA-LINK",
                Icon =
                    icon,
                ContextMenuStrip =
                    _menuNV,
                Visible =
                    false
            };

        NLServiceBrandTheme.ThemeApplied += OnThemeAppliedNV;

        _notifyIconNV.DoubleClick +=
            (_, _) =>
                OpenRequestedNV?.Invoke(
                    this,
                    EventArgs.Empty);
    }

    private void OnThemeAppliedNV(object? sender, string theme)
    {
        if (_disposedNV)
        {
            return;
        }

        Icon nextIcon = LoadThemeIcon(theme);
        Icon? previousOwned = _ownedIconNV;
        _notifyIconNV.Icon = nextIcon;
        if (!ReferenceEquals(previousOwned, nextIcon))
        {
            previousOwned?.Dispose();
        }
    }

    private Icon LoadThemeIcon(string? theme)
    {
        try
        {
            Uri uri = new Uri(NLServiceBrandTheme.GetWindowIconUri(theme), UriKind.Absolute);
            var resource = System.Windows.Application.GetResourceStream(uri);
            if (resource?.Stream is { } stream)
            {
                using (stream)
                {
                    var loaded = new Icon(stream);
                    _ownedIconNV = loaded;
                    return loaded;
                }
            }
        }
        catch
        {
        }

        string? executable = Environment.ProcessPath;
        _ownedIconNV = null;
        return !string.IsNullOrWhiteSpace(executable)
            ? Icon.ExtractAssociatedIcon(executable) ?? SystemIcons.Application
            : SystemIcons.Application;
    }

    public void ShowNV()
    {
        ThrowIfDisposedNV();

        _notifyIconNV.Visible =
            true;
    }

    public void HideNV()
    {
        if (_disposedNV)
        {
            return;
        }

        _notifyIconNV.Visible =
            false;
    }

    private void ThrowIfDisposedNV()
    {
        ObjectDisposedException.ThrowIf(
            _disposedNV,
            this);
    }

    public void Dispose()
    {
        if (_disposedNV)
        {
            return;
        }

        _disposedNV =
            true;

        NLServiceBrandTheme.ThemeApplied -= OnThemeAppliedNV;

        try
        {
            _notifyIconNV.Visible =
                false;
        }
        catch
        {
        }

        _notifyIconNV.Dispose();
        _ownedIconNV?.Dispose();
        _menuNV.Dispose();
    }
}
