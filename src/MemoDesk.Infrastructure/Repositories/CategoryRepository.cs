using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Repositories;

public sealed class CategoryRepository(IDbContextFactory<MemoDeskDbContext> dbFactory) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MemoItems.AsNoTracking()
            .Where(m => !m.IsDeleted && !m.IsArchived && m.CategoryId != null)
            .GroupBy(m => m.CategoryId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Count(), ct);
    }

    public async Task<Category> CreateAsync(Category category, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return category;
    }

    public async Task UpdateAsync(Category category, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Categories.Update(category);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var cat = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cat is not null)
        {
            db.Categories.Remove(cat);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<int> CountItemsByCategoryAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MemoItems.AsNoTracking().CountAsync(m => m.CategoryId == id, ct);
    }

    public async Task DeleteAndReassignAsync(Guid id, Guid? targetCategoryId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.MemoItems
            .Where(m => m.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.CategoryId, targetCategoryId), ct);

        var cat = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cat is not null)
        {
            db.Categories.Remove(cat);
            await db.SaveChangesAsync(ct);
        }
    }
}
