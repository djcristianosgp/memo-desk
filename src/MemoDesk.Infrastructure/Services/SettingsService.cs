using System.Text.Json;
using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;

namespace MemoDesk.Infrastructure.Services;

public sealed class SettingsService(IAppPaths paths) : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private AppSettings _current = new();

    public AppSettings Current => _current;

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        paths.EnsureCreated();
        if (!File.Exists(paths.SettingsFilePath))
        {
            _current = new AppSettings();
            await SaveAsync(_current, ct);
            return _current;
        }

        try
        {
            await using var stream = File.OpenRead(paths.SettingsFilePath);
            var loaded = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, ct);
            _current = loaded ?? new AppSettings();
        }
        catch
        {
            _current = new AppSettings();
        }
        return _current;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        paths.EnsureCreated();
        _current = settings;
        var tempPath = paths.SettingsFilePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, ct);
        }
        File.Move(tempPath, paths.SettingsFilePath, overwrite: true);
    }
}
