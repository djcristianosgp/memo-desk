using System.Net;
using System.Net.Http.Json;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Enums;
using MemoDesk.Core.Interfaces;
using MemoDesk.Core.Models;
using MemoDesk.Infrastructure;
using MemoDesk.Infrastructure.Persistence;
using MemoDesk.Network;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MemoDesk.Tests;

public sealed class NetworkSharingTests : IAsyncLifetime
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"MemoDeskNetTests_{Guid.NewGuid():N}");
    private ServiceProvider _provider = null!;
    private IMemoRepository _repo = null!;
    private ILocalShareServer _server = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMemoDeskInfrastructure(_tempRoot);
        services.AddMemoDeskNetwork();
        _provider = services.BuildServiceProvider();

        await _provider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var settingsService = _provider.GetRequiredService<ISettingsService>();
        var s = await settingsService.LoadAsync();
        s.LocalSharePort = 5190;
        await settingsService.SaveAsync(s);

        _repo = _provider.GetRequiredService<IMemoRepository>();
        _server = _provider.GetRequiredService<ILocalShareServer>();
    }

    public async Task DisposeAsync()
    {
        await _server.StopAsync();
        await _provider.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_tempRoot))
        {
            try { Directory.Delete(_tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task PrivateNote_IsNotAccessible_AndReadOnlyRejectsWrites_AndConflictReturns409()
    {
        var privateNote = await _repo.CreateAsync(new MemoItem
        {
            Title = "Privada",
            PlainTextContent = "Segredo",
            IsShared = false
        });

        var token = LocalShareServer.GenerateShareToken();
        var sharedReadOnly = await _repo.CreateAsync(new MemoItem
        {
            Title = "Compartilhada RO",
            PlainTextContent = "Conteúdo inicial",
            IsShared = true,
            ShareMode = ShareAccessMode.ReadOnly,
            ShareToken = token
        });

        await _server.EnsureStateAsync();
        Assert.True(_server.IsRunning);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_server.Port}") };

        // 1. Private note must return 401 Unauthorized
        var privResp = await http.GetAsync($"/api/share/{privateNote.Id}?token={token}");
        Assert.Equal(HttpStatusCode.Unauthorized, privResp.StatusCode);

        // 2. Shared ReadOnly note can be read with valid token
        var roGet = await http.GetAsync($"/api/share/{sharedReadOnly.Id}?token={token}");
        Assert.Equal(HttpStatusCode.OK, roGet.StatusCode);

        // 3. Shared ReadOnly rejects PUT with 403 Forbidden
        var roPut = await http.PutAsJsonAsync(
            $"/api/share/{sharedReadOnly.Id}?token={token}",
            new SharedNoteUpdateRequest("Hack", "Alterado", sharedReadOnly.Version));
        Assert.Equal(HttpStatusCode.Forbidden, roPut.StatusCode);

        // 4. Switch to ReadWrite and test optimistic concurrency 409
        sharedReadOnly.ShareMode = ShareAccessMode.ReadWrite;
        sharedReadOnly = await _repo.UpdateAsync(sharedReadOnly);

        var okPut = await http.PutAsJsonAsync(
            $"/api/share/{sharedReadOnly.Id}?token={token}",
            new SharedNoteUpdateRequest("Atualizado LAN", "Novo texto", sharedReadOnly.Version));
        Assert.Equal(HttpStatusCode.OK, okPut.StatusCode);

        // Stale version must return 409 Conflict without overwriting
        var conflictPut = await http.PutAsJsonAsync(
            $"/api/share/{sharedReadOnly.Id}?token={token}",
            new SharedNoteUpdateRequest("Conflito", "Texto antigo", sharedReadOnly.Version));
        Assert.Equal(HttpStatusCode.Conflict, conflictPut.StatusCode);

        var finalDb = await _repo.GetByIdAsync(sharedReadOnly.Id);
        Assert.Equal("Atualizado LAN", finalDb!.Title);
    }
}
