using MemoDesk.Core.Entities;

namespace MemoDesk.Core.Interfaces;

public interface IReminderRepository
{
    Task<IReadOnlyList<Reminder>> GetAllAsync(bool includeCompleted = true, CancellationToken ct = default);
    Task<IReadOnlyList<Reminder>> GetDuePendingAsync(DateTime utcNow, CancellationToken ct = default);
    Task<int> GetActiveCountAsync(CancellationToken ct = default);
    Task<Reminder?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Reminder> CreateAsync(Reminder reminder, CancellationToken ct = default);
    Task UpdateAsync(Reminder reminder, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
