using MemoDesk.Core.Entities;
using MemoDesk.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MemoDesk.Infrastructure.Persistence;

public sealed class DatabaseInitializer(
    IDbContextFactory<MemoDeskDbContext> dbFactory,
    IAppPaths paths,
    IBackupService backupService,
    ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        paths.EnsureCreated();

        if (File.Exists(paths.DatabaseFilePath))
        {
            try
            {
                await using var checkDb = await dbFactory.CreateDbContextAsync(ct);
                var pending = await checkDb.Database.GetPendingMigrationsAsync(ct);
                if (pending.Any())
                {
                    await backupService.CreateBackupAsync("pre-migration", ct);
                }
                else
                {
                    await backupService.EnforceRetentionPolicyAsync(5, ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Não foi possível verificar ou criar backup pré-migração.");
            }
        }

        try
        {
            await ApplyMigrationsAndSeedAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao inicializar banco SQLite. Tentando recuperação segura.");
            await RecoverCorruptDatabaseAsync(ct);
        }
    }

    private async Task ApplyMigrationsAndSeedAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;", ct);

        if (!await db.Categories.AnyAsync(ct))
        {
            db.Categories.AddRange(
                new Category { Id = Guid.NewGuid(), Name = "Trabalho", ColorHex = "#FEF08A", SortOrder = 1 },
                new Category { Id = Guid.NewGuid(), Name = "Pessoal", ColorHex = "#BBF7D0", SortOrder = 2 },
                new Category { Id = Guid.NewGuid(), Name = "Projetos", ColorHex = "#BAE6FD", SortOrder = 3 }
            );
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task RecoverCorruptDatabaseAsync(CancellationToken ct)
    {
        if (File.Exists(paths.DatabaseFilePath))
        {
            var corruptCopy = Path.Combine(
                paths.BackupsDirectory,
                $"corrupt-{DateTime.UtcNow:yyyyMMdd-HHmmss}.db");
            File.Move(paths.DatabaseFilePath, corruptCopy, overwrite: true);
        }

        var latestBackup = backupService.ListBackups().FirstOrDefault();
        if (latestBackup is not null)
        {
            try
            {
                await backupService.RestoreBackupAsync(latestBackup.FullName, ct);
                await ApplyMigrationsAndSeedAsync(ct);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Restauração do backup mais recente falhou; criando novo banco limpo.");
                if (File.Exists(paths.DatabaseFilePath))
                {
                    File.Delete(paths.DatabaseFilePath);
                }
            }
        }

        await ApplyMigrationsAndSeedAsync(ct);
    }
}
