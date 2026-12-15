using MemoDesk.Core.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace MemoDesk.Infrastructure.Services;

public sealed class BackupService(
    IAppPaths paths,
    ISettingsService settingsService,
    ILogger<BackupService> logger) : IBackupService
{
    public async Task<string> CreateBackupToAsync(string destinationFilePath, CancellationToken ct = default)
    {
        if (!File.Exists(paths.DatabaseFilePath))
            throw new FileNotFoundException("Banco de dados não encontrado para backup.", paths.DatabaseFilePath);

        var dir = Path.GetDirectoryName(destinationFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        await using var source = new SqliteConnection($"Data Source={paths.DatabaseFilePath}");
        await using var destination = new SqliteConnection($"Data Source={destinationFilePath}");
        await source.OpenAsync(ct);
        await destination.OpenAsync(ct);
        source.BackupDatabase(destination);

        var settings = settingsService.Current;
        settings.LastBackupAtUtc = DateTime.UtcNow;
        await settingsService.SaveAsync(settings, ct);

        logger.LogInformation("Backup manual salvo em {BackupPath}", destinationFilePath);
        return destinationFilePath;
    }

    public async Task<string> CreateBackupAsync(string reason = "manual", CancellationToken ct = default)
    {
        paths.EnsureCreated();
        if (!File.Exists(paths.DatabaseFilePath))
            throw new FileNotFoundException("Banco de dados não encontrado para backup.", paths.DatabaseFilePath);

        var safeReason = string.Concat(reason.Where(c => char.IsLetterOrDigit(c) || c == '-'));
        var fileName = $"memodesk-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{safeReason}.db";
        var destPath = Path.Combine(paths.BackupsDirectory, fileName);

        await using var source = new SqliteConnection($"Data Source={paths.DatabaseFilePath}");
        await using var destination = new SqliteConnection($"Data Source={destPath}");
        await source.OpenAsync(ct);
        await destination.OpenAsync(ct);
        source.BackupDatabase(destination);

        var settings = settingsService.Current;
        settings.LastBackupAtUtc = DateTime.UtcNow;
        await settingsService.SaveAsync(settings, ct);

        await EnforceRetentionPolicyAsync(settings.MaxBackupRetentionCount, ct);
        logger.LogInformation("Backup criado com sucesso em {BackupPath}", destPath);
        return destPath;
    }

    public Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default)
    {
        if (!File.Exists(backupFilePath))
            throw new FileNotFoundException("Arquivo de backup não encontrado.", backupFilePath);

        paths.EnsureCreated();
        SqliteConnection.ClearAllPools();
        File.Copy(backupFilePath, paths.DatabaseFilePath, overwrite: true);

        var walPath = paths.DatabaseFilePath + "-wal";
        var shmPath = paths.DatabaseFilePath + "-shm";
        if (File.Exists(walPath)) File.Delete(walPath);
        if (File.Exists(shmPath)) File.Delete(shmPath);

        logger.LogInformation("Banco restaurado a partir de {BackupPath}", backupFilePath);
        return Task.CompletedTask;
    }

    public IReadOnlyList<FileInfo> ListBackups()
    {
        if (!Directory.Exists(paths.BackupsDirectory)) return [];
        return new DirectoryInfo(paths.BackupsDirectory)
            .GetFiles("memodesk-*.db")
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ToList();
    }

    public Task EnforceRetentionPolicyAsync(int maxBackups, CancellationToken ct = default)
    {
        if (maxBackups < 1) maxBackups = 1;
        var backups = ListBackups();
        foreach (var old in backups.Skip(maxBackups))
        {
            try
            {
                old.Delete();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Não foi possível remover backup antigo {File}", old.FullName);
            }
        }
        return Task.CompletedTask;
    }
}
