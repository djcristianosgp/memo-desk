using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using WpfApplication = System.Windows.Application;

namespace MemoDesk.App.Services;

public enum TrayBalloonTarget
{
    Messenger,
    Reminders
}

public sealed class TrayIconService : IDisposable
{
    private NotifyIcon? _notifyIcon;
    private TrayBalloonTarget _lastBalloonTarget = TrayBalloonTarget.Messenger;

    public event Action? OpenCentralRequested;
    public event Action? QuickMessageRequested;
    public event Action? NewNoteRequested;
    public event Action? NewChecklistRequested;
    public event Action? RestoreWidgetsRequested;
    public event Action? HideWidgetsRequested;
    public event Action? ExitRequested;
    public event Action<TrayBalloonTarget>? BalloonClicked;

    public void Initialize()
    {
        Icon? icon = null;
        try
        {
            var streamInfo = WpfApplication.GetResourceStream(new Uri("pack://application:,,,/Assets/memodesk.ico"));
            if (streamInfo is not null)
                icon = new Icon(streamInfo.Stream);
        }
        catch { }

        icon ??= SystemIcons.Application;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir Central de organização", null, (_, _) => OpenCentralRequested?.Invoke());
        menu.Items.Add("Mensagem rápida", null, (_, _) => QuickMessageRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Nova nota flutuante", null, (_, _) => NewNoteRequested?.Invoke());
        menu.Items.Add("Novo checklist", null, (_, _) => NewChecklistRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Restaurar widgets", null, (_, _) => RestoreWidgetsRequested?.Invoke());
        menu.Items.Add("Ocultar todos os widgets", null, (_, _) => HideWidgetsRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Encerrar completamente", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon = new NotifyIcon
        {
            Icon = icon,
            Text = "MemoDesk — Notas e widgets flutuantes",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenCentralRequested?.Invoke();
        _notifyIcon.BalloonTipClicked += (_, _) => BalloonClicked?.Invoke(_lastBalloonTarget);
    }

    public void ShowBalloon(
        string title,
        string message,
        ToolTipIcon icon = ToolTipIcon.Info,
        TrayBalloonTarget target = TrayBalloonTarget.Messenger)
    {
        _lastBalloonTarget = target;
        _notifyIcon?.ShowBalloonTip(5000, title, message, icon);
    }

    public void Dispose()
    {
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }
}
