using DistributedCacheDemo.Repositories;
using DistributedCacheDemo.Services;

namespace DistributedCacheDemo.Extensions
{
    // Gom phần đăng ký DI của project vào một chỗ → Program.cs chỉ còn một dòng builder.Services.AddApplicationServices()
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddApplicationServices(this IServiceCollection services)
        {
            // Scrutor: quét assembly, tự đăng ký mọi class trong 2 namespace Services và Repositories
            // → thêm class mới (vd. OrderService) không phải sửa file này.
            services.Scan(scan => scan
                .FromAssemblyOf<TodoService>()
                // Lọc theo namespace — không lọc thì quét cả AppDbContext, controller...
                .AddClasses(classes => classes.InNamespaces(
                    typeof(TodoService).Namespace!,
                    typeof(TodoRepository).Namespace!))
                // TodoService → ITodoService, UnitOfWork → IUnitOfWork...
                .AsImplementedInterfaces()
                // Scoped: phụ thuộc AppDbContext (Scoped) — Singleton sẽ thành captive dependency (buổi 25)
                .WithScopedLifetime());

            return services;
        }
    }
}
