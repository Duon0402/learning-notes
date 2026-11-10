using ArchLab.Application.Events;
using ArchLab.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArchLab.Infrastructure;

// Mỗi tầng ngoài tự khai báo service của nó; Api chỉ gọi builder.Services.AddInfrastructure()
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IEventRepository, InMemoryEventRepository>();

        return services;
    }
}
