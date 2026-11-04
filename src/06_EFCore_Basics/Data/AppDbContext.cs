using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace EFCoreBasics.Data
{
    public class AppDbContext : DbContext
    {
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<Post> Posts { get; set; } = null!;


        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // Sử dụng SQLite cục bộ phục vụ lab thực hành.
            // Dùng đường dẫn tuyệt đối tới thư mục project để `dotnet ef`, `dotnet run` và F5
            // luôn trỏ cùng một file, bất kể thư mục đang chạy lệnh là gì.
            var dbPath = Path.Combine(GetProjectDirectory(), "efcore_basics.db");
            optionsBuilder.UseSqlite($"Data Source={dbPath}");
        }

        // [CallerFilePath] được compiler điền đường dẫn của file này (Data/AppDbContext.cs) lúc build,
        // nên lùi lên một cấp là ra thư mục project.
        private static string GetProjectDirectory([CallerFilePath] string sourceFilePath = "")
        {
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, ".."));
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Cấu hình bảng Users bằng Fluent API trực tiếp
            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("Users");
                entity.HasKey(u => u.Id);

                entity.Property(u => u.Username)
                    .IsRequired()
                    .HasMaxLength(50);

                entity.Property(u => u.Email)
                    .IsRequired()
                    .HasMaxLength(150);

                // Đặt Unique Index lên Email
                entity.HasIndex(u => u.Email).IsUnique();

                entity.Property(u => u.CreatedAt)
                    .HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // Tự động quét và nạp toàn bộ các class cấu hình triển khai IEntityTypeConfiguration trong Assembly
            modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        }
    }
}
