using System.Windows.Forms;
using System.Windows.Threading;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace MemoDesk.App.Services;

public sealed class ReminderNotificationService : IDisposable
{
    private readonly IReminderRepository _reminderRepo;
    private readonly ISettingsService _settingsService;
    private readonly TrayIconService _trayIcon;
    private readonly ILogger<ReminderNotificationService> _logger;
    private readonly DispatcherTimer _timer;
    private bool _isChecking;

    public event Action<Reminder>? ReminderTriggered;

    public ReminderNotificationService(
        IReminderRepository reminderRepo,
        ISettingsService settingsService,
        TrayIconService trayIcon,
        ILogger<ReminderNotificationService> logger)
    {
        _reminderRepo = reminderRepo;
        _settingsService = settingsService;
        _trayIcon = trayIcon;
        _logger = logger;

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _timer.Tick += async (_, _) => await CheckDueRemindersAsync();
    }

    public void Start()
    {
        _timer.Start();
        _ = CheckDueRemindersAsync();
    }

    public async Task CheckDueRemindersAsync()
    {
        if (_isChecking) return;
        _isChecking = true;

        try
        {
            if (IsWithinQuietHours(_settingsService.Current))
                return;

            var nowUtc = DateTime.UtcNow;
            var dueReminders = await _reminderRepo.GetDuePendingAsync(nowUtc);
            foreach (var reminder in dueReminders)
            {
                var body = string.IsNullOrWhiteSpace(reminder.Description)
                    ? $"Horário: {reminder.RemindAtLocal:dd/MM/yyyy HH:mm}"
                    : reminder.Description.Length > 140
                        ? reminder.Description[..137] + "..."
                        : reminder.Description;

                _trayIcon.ShowBalloon(
                    $"Lembrete: {reminder.Title}",
                    body,
                    ToolTipIcon.Info,
                    TrayBalloonTarget.Reminders);

                reminder.LastTriggeredAtUtc = nowUtc;
                await _reminderRepo.UpdateAsync(reminder);
                ReminderTriggered?.Invoke(reminder);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Erro ao verificar lembretes pendentes.");
        }
        finally
        {
            _isChecking = false;
        }
    }

    private static bool IsWithinQuietHours(AppSettings settings)
    {
        if (!settings.QuietHoursEnabled) return false;
        if (!TimeSpan.TryParse(settings.QuietHoursStart, out var start)) return false;
        if (!TimeSpan.TryParse(settings.QuietHoursEnd, out var end)) return false;

        var now = DateTime.Now.TimeOfDay;
        if (start <= end)
            return now >= start && now <= end;
        return now >= start || now <= end;
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
