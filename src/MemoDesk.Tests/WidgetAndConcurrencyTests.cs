using MemoDesk.Core.Entities;
using MemoDesk.Core.Exceptions;
using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MemoDesk.Tests;

public sealed class WidgetAndConcurrencyTests : IAsyncLifetime
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskWidgetTests_{Guid.NewGuid():N}");
    private ServiceProvider _provider = null!;
    private IMemoRepository _repo = null!;
    private IAppPaths _paths = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoDeskInfrastructure(_tempRoot);
        _provider = services.BuildServiceProvider();

        await _provider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        _repo = _provider.GetRequiredService<IMemoRepository>();
        _paths = _provider.GetRequiredService<IAppPaths>();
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
    public async Task ClosedWidget_PreservesContentAndPosition_AndCanBeReopened()
    {
        var note = await _repo.CreateAsync(new MemoItem
        {
            Title = "Widget Persistente",
            PlainTextContent = "Conteúdo importante do widget",
            IsWidgetOpen = true,
            WidgetLeft = 180,
            WidgetTop = 220,
            WidgetWidth = 360,
            WidgetHeight = 400
        });

        // Simulate closing widget
        note.IsWidgetOpen = false;
        note = await _repo.UpdateAsync(note);

        var openWidgets = await _repo.GetOpenWidgetsAsync();
        Assert.DoesNotContain(openWidgets, w => w.Id == note.Id);

        // Re-open widget and verify content & position remain intact
        var reloaded = await _repo.GetByIdAsync(note.Id);
        Assert.NotNull(reloaded);
        Assert.Equal("Widget Persistente", reloaded!.Title);
        Assert.Equal("Conteúdo importante do widget", reloaded.PlainTextContent);
        Assert.Equal(180, reloaded.WidgetLeft);
        Assert.Equal(220, reloaded.WidgetTop);
    }

    [Fact]
    public async Task ConcurrentEdit_ThrowsConcurrencyConflictException_WithoutSilentOverwrite()
    {
        var note = await _repo.CreateAsync(new MemoItem
        {
            Title = "Original",
            PlainTextContent = "Versão 1"
        });

        var copyA = await _repo.GetByIdAsync(note.Id);
        var copyB = await _repo.GetByIdAsync(note.Id);

        copyA!.PlainTextContent = "Versão 2 (A)";
        await _repo.UpdateAsync(copyA, checkConcurrency: true);

        copyB!.PlainTextContent = "Versão 2 (B)";
        var ex = await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            _repo.UpdateAsync(copyB, checkConcurrency: true));

        Assert.NotNull(ex.CurrentDatabaseItem);
        Assert.Equal("Versão 2 (A)", ex.CurrentDatabaseItem!.PlainTextContent);
        Assert.Equal("Versão 2 (B)", ex.AttemptedContent);
    }

    [Fact]
    public void DatabasePath_IsOutsideAppBaseDirectory()
    {
        var baseDir = Path.GetFullPath(AppContext.BaseDirectory);
        var dbDir = Path.GetFullPath(_paths.DataDirectory);
        Assert.False(dbDir.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase));
    }
}
