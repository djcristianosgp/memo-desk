using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Exceptions;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MemoDesk.Infrastructure.Repositories;

public sealed class MemoRepository(IDbContextFactory<MemoDeskDbContext> dbFactory) : IMemoRepository
{
    private static readonly SemaphoreSlim WriteGate = new(1, 1);

    public async Task<IReadOnlyList<MemoItem>> QueryAsync(MemoQueryFilter filter, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        IQueryable<MemoItem> query = db.MemoItems
            .AsNoTracking()
            .Include(m => m.Category)
            .Include(m => m.ChecklistItems.OrderBy(c => c.SortOrder))
            .Include(m => m.Attachments);

        if (filter.IsDeleted.HasValue)
            query = query.Where(m => m.IsDeleted == filter.IsDeleted.Value);

        if (filter.IsArchived.HasValue)
            query = query.Where(m => m.IsArchived == filter.IsArchived.Value);

        if (filter.Type.HasValue)
            query = query.Where(m => m.Type == filter.Type.Value);

        if (filter.CategoryId.HasValue)
            query = query.Where(m => m.CategoryId == filter.CategoryId.Value);

        if (filter.IsFavorite.HasValue)
            query = query.Where(m => m.IsFavorite == filter.IsFavorite.Value);

        if (filter.IsWidgetOpen.HasValue)
            query = query.Where(m => m.IsWidgetOpen == filter.IsWidgetOpen.Value);

        if (filter.IsShared.HasValue)
            query = query.Where(m => m.IsShared == filter.IsShared.Value);

        if (filter.TaskStatus.HasValue)
            query = query.Where(m => m.TaskStatus == filter.TaskStatus.Value);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = filter.SearchText.Trim().ToLowerInvariant();
            query = query.Where(m =>
                m.Title.ToLower().Contains(term) ||
                m.PlainTextContent.ToLower().Contains(term) ||
                m.Tags.ToLower().Contains(term));
        }

        query = filter.SortByCreatedDesc
            ? query.OrderByDescending(m => m.IsPinned).ThenByDescending(m => m.CreatedAtUtc)
            : query.OrderByDescending(m => m.IsPinned).ThenByDescending(m => m.UpdatedAtUtc);

        return await query.ToListAsync(ct);
    }

    public async Task<MemoItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MemoItems
            .AsNoTracking()
            .Include(m => m.Category)
            .Include(m => m.ChecklistItems.OrderBy(c => c.SortOrder))
            .Include(m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == id, ct);
    }

    public async Task<DashboardStats> GetDashboardStatsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var active = db.MemoItems.AsNoTracking().Where(m => !m.IsDeleted && !m.IsArchived);

        var totalActive = await active.CountAsync(ct);
        var pendingTasks = await active.CountAsync(m =>
            m.Type == MemoItemType.Task &&
            (m.TaskStatus == MemoTaskStatus.Pending || m.TaskStatus == MemoTaskStatus.InProgress), ct);
        var completedTasks = await db.MemoItems.AsNoTracking().CountAsync(m =>
            !m.IsDeleted && m.Type == MemoItemType.Task && m.TaskStatus == MemoTaskStatus.Completed, ct);
        var openWidgets = await active.CountAsync(m => m.IsWidgetOpen, ct);
        var checklists = await active.CountAsync(m => m.Type == MemoItemType.Checklist, ct);
        var favorites = await active.CountAsync(m => m.IsFavorite, ct);
        var archived = await db.MemoItems.AsNoTracking().CountAsync(m => !m.IsDeleted && m.IsArchived, ct);
        var shared = await active.CountAsync(m => m.IsShared, ct);

        return new DashboardStats(
            totalActive, pendingTasks, completedTasks, openWidgets,
            checklists, favorites, archived, shared);
    }

    public async Task<MemoItem> CreateAsync(MemoItem item, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            item.CreatedAtUtc = DateTime.UtcNow;
            item.UpdatedAtUtc = item.CreatedAtUtc;
            item.Version = 1;
            item.Category = null;
            foreach (var ci in item.ChecklistItems)
                ci.MemoItemId = item.Id;

            db.MemoItems.Add(item);
            await db.SaveChangesAsync(ct);
            return await GetByIdAsync(item.Id, ct) ?? item;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<MemoItem> UpdateAsync(MemoItem item, bool checkConcurrency = true, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var existing = await db.MemoItems
                .Include(m => m.ChecklistItems)
                .Include(m => m.Attachments)
                .FirstOrDefaultAsync(m => m.Id == item.Id, ct)
                ?? throw new InvalidOperationException($"Nota {item.Id} não encontrada.");

            if (checkConcurrency && existing.Version != item.Version)
            {
                throw new ConcurrencyConflictException(
                    "Conflito de edição detectado: o conteúdo foi alterado por outro usuário ou janela.",
                    existing,
                    item.Title,
                    item.PlainTextContent);
            }

            existing.Type = item.Type;
            existing.Title = item.Title;
            existing.PlainTextContent = item.PlainTextContent;
            existing.RichContent = item.RichContent;
            existing.CategoryId = item.CategoryId;
            existing.Tags = item.Tags;
            existing.ColorPreset = item.ColorPreset;
            existing.BackgroundHex = item.BackgroundHex;
            existing.HeaderHex = item.HeaderHex;
            existing.TextHex = item.TextHex;
            existing.FontFamily = item.FontFamily;
            existing.FontSize = item.FontSize;
            existing.WidgetLeft = item.WidgetLeft;
            existing.WidgetTop = item.WidgetTop;
            existing.WidgetWidth = item.WidgetWidth;
            existing.WidgetHeight = item.WidgetHeight;
            existing.WidgetOpacity = item.WidgetOpacity;
            existing.IsAlwaysOnTop = item.IsAlwaysOnTop;
            existing.IsWidgetOpen = item.IsWidgetOpen;
            existing.IsCollapsed = item.IsCollapsed;
            existing.CollapseOnFocusLoss = item.CollapseOnFocusLoss;
            existing.IsPinned = item.IsPinned;
            existing.IsFavorite = item.IsFavorite;
            existing.IsArchived = item.IsArchived;
            existing.IsDeleted = item.IsDeleted;
            existing.DeletedAtUtc = item.DeletedAtUtc;
            existing.DueDateUtc = item.DueDateUtc;
            existing.ReminderAtUtc = item.ReminderAtUtc;
            existing.CompletedAtUtc = item.CompletedAtUtc;
            existing.Priority = item.Priority;
            existing.TaskStatus = item.TaskStatus;
            existing.IsShared = item.IsShared;
            existing.ShareMode = item.ShareMode;
            existing.ShareToken = item.ShareToken;
            existing.Version = existing.Version + 1;
            existing.UpdatedAtUtc = DateTime.UtcNow;

            // Sync checklist items
            var incomingIds = item.ChecklistItems.Select(c => c.Id).ToHashSet();
            var toRemove = existing.ChecklistItems.Where(c => !incomingIds.Contains(c.Id)).ToList();
            db.ChecklistItems.RemoveRange(toRemove);

            foreach (var incoming in item.ChecklistItems)
            {
                var current = existing.ChecklistItems.FirstOrDefault(c => c.Id == incoming.Id);
                if (current is null)
                {
                    db.ChecklistItems.Add(new ChecklistItem
                    {
                        Id = incoming.Id == Guid.Empty ? Guid.NewGuid() : incoming.Id,
                        MemoItemId = existing.Id,
                        Text = incoming.Text,
                        IsCompleted = incoming.IsCompleted,
                        SortOrder = incoming.SortOrder,
                        CreatedAtUtc = incoming.CreatedAtUtc == default ? DateTime.UtcNow : incoming.CreatedAtUtc,
                        CompletedAtUtc = incoming.CompletedAtUtc
                    });
                }
                else
                {
                    current.Text = incoming.Text;
                    current.IsCompleted = incoming.IsCompleted;
                    current.SortOrder = incoming.SortOrder;
                    current.CompletedAtUtc = incoming.CompletedAtUtc;
                }
            }

            await db.SaveChangesAsync(ct);
            return await GetByIdAsync(existing.Id, ct) ?? existing;
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task SoftDeleteAsync(Guid id, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var item = await db.MemoItems.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null) return;
            item.IsDeleted = true;
            item.IsWidgetOpen = false;
            item.DeletedAtUtc = DateTime.UtcNow;
            item.UpdatedAtUtc = DateTime.UtcNow;
            item.Version++;
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var item = await db.MemoItems.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null) return;
            item.IsDeleted = false;
            item.IsArchived = false;
            item.DeletedAtUtc = null;
            item.UpdatedAtUtc = DateTime.UtcNow;
            item.Version++;
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task HardDeleteAsync(Guid id, CancellationToken ct = default)
    {
        await WriteGate.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var item = await db.MemoItems.FirstOrDefaultAsync(m => m.Id == id, ct);
            if (item is null) return;
            db.MemoItems.Remove(item);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            WriteGate.Release();
        }
    }

    public async Task<IReadOnlyList<MemoItem>> GetOpenWidgetsAsync(CancellationToken ct = default) =>
        await QueryAsync(new MemoQueryFilter { IsWidgetOpen = true, IsDeleted = false, IsArchived = false }, ct);

    public async Task<IReadOnlyList<MemoItem>> GetSharedNotesAsync(CancellationToken ct = default) =>
        await QueryAsync(new MemoQueryFilter { IsShared = true, IsDeleted = false, IsArchived = null }, ct);

    public async Task<MemoItem?> GetByShareAccessAsync(Guid id, string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.MemoItems
            .AsNoTracking()
            .Include(m => m.ChecklistItems.OrderBy(c => c.SortOrder))
            .FirstOrDefaultAsync(m =>
                m.Id == id &&
                !m.IsDeleted &&
                m.IsShared &&
                m.ShareToken == token, ct);
    }
}
