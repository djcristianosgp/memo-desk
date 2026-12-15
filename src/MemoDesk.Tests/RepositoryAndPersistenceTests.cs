using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MemoDesk.Tests;

public sealed class RepositoryAndPersistenceTests : IAsyncLifetime
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskTests_{Guid.NewGuid():N}");
    private ServiceProvider _provider = null!;
    private IMemoRepository _repo = null!;
    private ICategoryRepository _catRepo = null!;
    private IBackupService _backup = null!;
    private ISettingsService _settings = null!;
    private IAttachmentService _attachments = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoDeskInfrastructure(_tempRoot);
        _provider = services.BuildServiceProvider();

        var init = _provider.GetRequiredService<DatabaseInitializer>();
        await init.InitializeAsync();

        _repo = _provider.GetRequiredService<IMemoRepository>();
        _catRepo = _provider.GetRequiredService<ICategoryRepository>();
        _backup = _provider.GetRequiredService<IBackupService>();
        _settings = _provider.GetRequiredService<ISettingsService>();
        _attachments = _provider.GetRequiredService<IAttachmentService>();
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
    public async Task CreateUpdateSoftDeleteAndRestoreNote_WorksEndToEnd()
    {
        var created = await _repo.CreateAsync(new MemoItem
        {
            Title = "Pauta Q4",
            PlainTextContent = "Revisar metas",
            Type = MemoItemType.Note,
            ColorPreset = NoteColorPreset.Yellow
        });

        Assert.Equal(1, created.Version);
        Assert.False(created.IsDeleted);

        created.Title = "Pauta Q4 Atualizada";
        var updated = await _repo.UpdateAsync(created);
        Assert.Equal(2, updated.Version);
        Assert.Equal("Pauta Q4 Atualizada", updated.Title);

        await _repo.SoftDeleteAsync(updated.Id);
        var active = await _repo.QueryAsync(new MemoQueryFilter { IsDeleted = false });
        Assert.DoesNotContain(active, n => n.Id == updated.Id);

        await _repo.RestoreAsync(updated.Id);
        var restored = await _repo.GetByIdAsync(updated.Id);
        Assert.NotNull(restored);
        Assert.False(restored!.IsDeleted);
    }

    [Fact]
    public async Task ChecklistAndTask_ComputeProgressAndStats()
    {
        var categories = await _catRepo.GetAllAsync();
        Assert.NotEmpty(categories);

        var checklist = await _repo.CreateAsync(new MemoItem
        {
            Title = "Lançamento v1.0",
            Type = MemoItemType.Checklist,
            CategoryId = categories[0].Id,
            ChecklistItems =
            [
                new ChecklistItem { Text = "Item 1", IsCompleted = true, SortOrder = 1 },
                new ChecklistItem { Text = "Item 2", IsCompleted = true, SortOrder = 2 },
                new ChecklistItem { Text = "Item 3", IsCompleted = false, SortOrder = 3 }
            ]
        });

        Assert.Equal(2, checklist.CompletedChecklistCount);
        Assert.Equal(3, checklist.TotalChecklistCount);
        Assert.Equal(67, checklist.ChecklistProgressPercent);

        await _repo.CreateAsync(new MemoItem
        {
            Title = "Revisar contrato",
            Type = MemoItemType.Task,
            Priority = TaskPriority.High,
            TaskStatus = MemoTaskStatus.Pending
        });

        var stats = await _repo.GetDashboardStatsAsync();
        Assert.Equal(1, stats.PendingTasksCount);
        Assert.Equal(1, stats.ChecklistsCount);
    }

    [Fact]
    public async Task BackupAndRestore_PreservesDataAndAttachments()
    {
        var note = await _repo.CreateAsync(new MemoItem { Title = "Nota Importante", PlainTextContent = "Dados críticos" });
        var srcFile = Path.Combine(_tempRoot, "sample.txt");
        await File.WriteAllTextAsync(srcFile, "conteudo anexo");
        var att = await _attachments.SaveFileAttachmentAsync(note.Id, srcFile, isInlineImage: false);

        var backupPath = await _backup.CreateBackupAsync("test");
        Assert.True(File.Exists(backupPath));

        // Modify note after backup
        note.Title = "Alterada";
        await _repo.UpdateAsync(note);

        // Restore backup
        await _backup.RestoreBackupAsync(backupPath);
        var restored = await _repo.GetByIdAsync(note.Id);
        Assert.NotNull(restored);
        Assert.Equal("Nota Importante", restored!.Title);
        Assert.True(File.Exists(_attachments.ResolveAbsolutePath(att.StoredRelativePath)));
    }

    [Fact]
    public async Task Settings_PersistOutsideInstallFolder()
    {
        var s = await _settings.LoadAsync();
        s.Theme = ThemePreference.Dark;
        s.LocalSharePort = 5123;
        await _settings.SaveAsync(s);

        var reloaded = await _settings.LoadAsync();
        Assert.Equal(ThemePreference.Dark, reloaded.Theme);
        Assert.Equal(5123, reloaded.LocalSharePort);
    }
}
