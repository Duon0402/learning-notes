using EFCoreBasics.Data;
using EFCoreBasics.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace EFCoreBasics;

public static class Program
{
    public static async Task Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        Console.WriteLine("=============================================================");
        Console.WriteLine(" KIỂM CHỨNG EF CORE: DBCONTEXT, CODE-FIRST VÀ FLUENT API");
        Console.WriteLine("=============================================================");

        using var context = new AppDbContext();

        // Đảm bảo database được tạo theo Model Schema
        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();
        Console.WriteLine("1. Database SQLite đã được khởi tạo thành công theo Schema.");

        // 1. Thêm mới User kèm theo Posts trong cùng một Unit of Work
        var user = new User
        {
            Username = "developer_pro",
            Email = "dev@example.com",
            Posts = new List<Post>
            {
                new Post { Title = "Tìm hiểu DbContext trong EF Core", Content = "Bản chất Unit of Work...", IsPublished = true },
                new Post { Title = "Fluent API vs Data Annotations", Content = "Tại sao nên dùng Fluent API...", IsPublished = false }
            }
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();
        Console.WriteLine($"2. Đã lưu User Id = {user.Id} kèm theo {user.Posts.Count} Posts vào DB.");

        // 2. Truy vấn dữ liệu có nạp quan hệ
        var savedUser = await context.Users
            .Include(u => u.Posts)
            .FirstOrDefaultAsync(u => u.Id == user.Id);

        if (savedUser != null)
        {
            Console.WriteLine($"\n[Truy vấn kiểm tra] User: {savedUser.Username} (Email: {savedUser.Email})");
            foreach (var post in savedUser.Posts)
            {
                Console.WriteLine($"  - Post ID: {post.Id} | Title: {post.Title} | Published: {post.IsPublished}");
            }
        }
    }
}