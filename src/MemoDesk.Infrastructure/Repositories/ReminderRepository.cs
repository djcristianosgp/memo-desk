using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Repositories;

public sealed class ReminderRepository(IDbContextFactory<MemoDeskDbContext> dbFactory) : IReminderRepository
{
    public async Task<IReadOnlyList<Reminder>> GetAllAsync(bool includeCompleted = true, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var query = db.Reminders.AsNoTracking();
        if (!includeCompleted)
            query = query.Where(r => !r.IsCompleted);

        return await query
            .OrderBy(r => r.IsCompleted)
            .ThenBy(r => r.RemindAtUtc)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Reminder>> GetDuePendingAsync(DateTime utcNow, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Reminders.AsNoTracking()
            .Where(r => !r.IsCompleted
                        && r.RemindAtUtc <= utcNow
                        && (r.LastTriggeredAtUtc == null || r.LastTriggeredAtUtc < r.RemindAtUtc))
            .OrderBy(r => r.RemindAtUtc)
            .ToListAsync(ct);
    }

    public async Task<int> GetActiveCountAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Reminders.AsNoTracking().CountAsync(r => !r.IsCompleted, ct);
    }

    public async Task<Reminder?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Reminders.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task<Reminder> CreateAsync(Reminder reminder, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        reminder.CreatedAtUtc = DateTime.UtcNow;
        reminder.UpdatedAtUtc = DateTime.UtcNow;
        db.Reminders.Add(reminder);
        await db.SaveChangesAsync(ct);
        return reminder;
    }

    public async Task UpdateAsync(Reminder reminder, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        reminder.UpdatedAtUtc = DateTime.UtcNow;
        db.Reminders.Update(reminder);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var entity = await db.Reminders.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity is not null)
        {
            db.Reminders.Remove(entity);
            await db.SaveChangesAsync(ct);
        }
    }
}
