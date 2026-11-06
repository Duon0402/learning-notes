using TodoApi.Services;

namespace TodoApi.Extensions
{
    // Gom phần đăng ký DI của project vào một chỗ → Program.cs chỉ còn một dòng builder.Services.AddApplicationServices()
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddApplicationServices(this IServiceCollection services)
        {
            // Scoped: service dùng AppDbContext (Scoped) — Singleton sẽ thành captive dependency (buổi 25)
            services.AddScoped<ITodoService, TodoService>();
            services.AddScoped<ICategoryService, CategoryService>();

            return services;
        }
    }
}
