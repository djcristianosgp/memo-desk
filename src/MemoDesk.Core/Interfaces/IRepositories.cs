using MemoDesk.Core.Entities;
using MemoDesk.Core.Models;

namespace MemoDesk.Core.Interfaces;

public interface IMemoRepository
{
    Task<IReadOnlyList<MemoItem>> QueryAsync(MemoQueryFilter filter, CancellationToken ct = default);
    Task<MemoItem?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<DashboardStats> GetDashboardStatsAsync(CancellationToken ct = default);
    Task<MemoItem> CreateAsync(MemoItem item, CancellationToken ct = default);
    Task<MemoItem> UpdateAsync(MemoItem item, bool checkConcurrency = true, CancellationToken ct = default);
    Task SoftDeleteAsync(Guid id, CancellationToken ct = default);
    Task RestoreAsync(Guid id, CancellationToken ct = default);
    Task HardDeleteAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<MemoItem>> GetOpenWidgetsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MemoItem>> GetSharedNotesAsync(CancellationToken ct = default);
    Task<MemoItem?> GetByShareAccessAsync(Guid id, string token, CancellationToken ct = default);
}

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsAsync(CancellationToken ct = default);
    Task<Category> CreateAsync(Category category, CancellationToken ct = default);
    Task UpdateAsync(Category category, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<int> CountItemsByCategoryAsync(Guid id, CancellationToken ct = default);
    Task DeleteAndReassignAsync(Guid id, Guid? targetCategoryId, CancellationToken ct = default);
}
