using MemoDesk.Core.Interfaces;
using MemoDesk.Infrastructure.Paths;
using MemoDesk.Infrastructure.Persistence;
using MemoDesk.Infrastructure.Repositories;
using MemoDesk.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MemoDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMemoDeskInfrastructure(
        this IServiceCollection services,
        string? customDataRoot = null)
    {
        var paths = new LocalAppPaths(customDataRoot);
        paths.EnsureCreated();

        services.AddSingleton<IAppPaths>(paths);
        services.AddSingleton<INoteSyncBus, NoteSyncBus>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IBackupService, BackupService>();
        services.AddSingleton<IAttachmentService, AttachmentService>();

        services.AddDbContextFactory<MemoDeskDbContext>(options =>
            options.UseSqlite($"Data Source={paths.DatabaseFilePath}"));

        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<IMemoRepository, MemoRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<IReminderRepository, ReminderRepository>();
        services.AddSingleton<IChatRepository, ChatRepository>();
        services.AddSingleton<IChatIdentityService, ChatIdentityService>();
        services.AddSingleton<IContactService, ContactService>();
        services.AddSingleton<ICollaborationService, CollaborationService>();

        return services;
    }
}
