using MemoDesk.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace MemoDesk.Network;

public static class DependencyInjection
{
    public static IServiceCollection AddMemoDeskNetwork(this IServiceCollection services)
    {
        services.AddSingleton<ILocalShareServer, LocalShareServer>();
        services.AddSingleton<IP2pMessengerService, P2pMessengerService>();
        return services;
    }
}
