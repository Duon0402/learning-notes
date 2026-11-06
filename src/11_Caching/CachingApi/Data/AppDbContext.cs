using Microsoft.EntityFrameworkCore;
using CachingApi.Models;

namespace CachingApi.Data
{
    public class AppDbContext : DbContext
    {
        // Options (provider, connection string) do AddDbContext trong Program.cs truyền vào qua DI
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<TodoItem> Todos => Set<TodoItem>();

        public DbSet<Category> Categories => Set<Category>();
    }
}
