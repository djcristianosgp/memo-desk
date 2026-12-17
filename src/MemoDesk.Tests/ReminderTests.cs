using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MemoDesk.Tests;

public sealed class ReminderTests : IAsyncLifetime
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskReminderTests_{Guid.NewGuid():N}");
    private ServiceProvider _provider = null!;
    private IReminderRepository _reminders = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoDeskInfrastructure(_tempRoot);
        _provider = services.BuildServiceProvider();

        var init = _provider.GetRequiredService<DatabaseInitializer>();
        await init.InitializeAsync();
        _reminders = _provider.GetRequiredService<IReminderRepository>();
    }

    public async Task DisposeAsync()
    {
        await _provider.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Create_QueryDue_Snooze_And_Delete_Reminder()
    {
        var now = DateTime.UtcNow;

        var due = await _reminders.CreateAsync(new Reminder
        {
            Title = "Reunião diária",
            Description = "Alinhar entregas",
            RemindAtUtc = now.AddMinutes(-2),
            Recurrence = ReminderRecurrence.Daily
        });

        await _reminders.CreateAsync(new Reminder
        {
            Title = "Lembrete futuro",
            RemindAtUtc = now.AddHours(2)
        });

        await _reminders.CreateAsync(new Reminder
        {
            Title = "Já concluído",
            RemindAtUtc = now.AddMinutes(-10),
            IsCompleted = true,
            CompletedAtUtc = now.AddMinutes(-5)
        });

        var pendingDue = await _reminders.GetDuePendingAsync(now);
        Assert.Single(pendingDue);
        Assert.Equal(due.Id, pendingDue[0].Id);
        Assert.Equal(2, await _reminders.GetActiveCountAsync());

        // Mark triggered so it doesn't fire again for the same RemindAtUtc
        due.LastTriggeredAtUtc = now;
        await _reminders.UpdateAsync(due);

        var afterTrigger = await _reminders.GetDuePendingAsync(now.AddSeconds(10));
        Assert.Empty(afterTrigger);

        // Snooze moves RemindAtUtc forward; once that new time arrives it is due again
        var snoozedTo = now.AddMinutes(10);
        due.RemindAtUtc = snoozedTo;
        await _reminders.UpdateAsync(due);

        var dueAfterSnooze = await _reminders.GetDuePendingAsync(snoozedTo.AddSeconds(1));
        Assert.Single(dueAfterSnooze);
        Assert.Equal(due.Id, dueAfterSnooze[0].Id);

        await _reminders.DeleteAsync(due.Id);
        Assert.Equal(1, await _reminders.GetActiveCountAsync());
    }
}
