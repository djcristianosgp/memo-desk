using MemoDesk.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace MemoDesk.Updater;

public static class DependencyInjection
{
    public static IServiceCollection AddMemoDeskUpdater(this IServiceCollection services)
    {
        services.AddSingleton<IUpdateService, GitHubUpdateService>();
        return services;
    }
}
