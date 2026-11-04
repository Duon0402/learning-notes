using EFCoreAdvanced.Data;
using EFCoreAdvanced.Entities;
using Microsoft.EntityFrameworkCore;

namespace EFCoreAdvanced;

public static class Program
{
    public static async Task Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        using var context = new AdvancedDbContext();

        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();

        // 1. Tạo dữ liệu mẫu
        var blog = new Blog
        {
            Name = "Lập Trình .NET Chuyên Sâu",
            Url = "https://example.com",
            Posts = new List<Post>
            {
                new Post
                {
                    Title = "Làm chủ ChangeTracker",
                    Content = "Bản chất Snapshot...",
                    Tags = new List<Tag>
                    {
                        new Tag { Name = "C#" },
                        new Tag { Name = "EFCore" }
                    }
                },
                new Post
                {
                    Title = "Chiến lược Split Query",
                    Content = "Giải quyết Cartesian Explosion...",
                    Tags = new List<Tag>
                    {
                        new Tag { Name = "Performance" }
                    }
                }
            }
        };

        context.Blogs.Add(blog);
        await context.SaveChangesAsync();

        Console.WriteLine("\n=== [HOÀN TẤT KHỞI TẠO DỮ LIỆU] ===\n");

        // 2. Thí nghiệm ChangeTracker: Quan sát biến đổi EntityState
        Console.WriteLine("=== [THÍ NGHIỆM 1: CHANGETRACKER VÀ ENTITYSTATE] ===");

        var trackingBlog = await context.Blogs.FirstAsync(b => b.Id == blog.Id);
        Console.WriteLine($"Trạng thái ban đầu: {context.Entry(trackingBlog).State}"); // Unchanged

        trackingBlog.Name = "Lập Trình .NET Thực Chiến (Đã đổi tên)";
        Console.WriteLine($"Trạng thái sau khi sửa thuộc tính: {context.Entry(trackingBlog).State}"); // Modified

        // 3. Thí nghiệm AsNoTracking
        Console.WriteLine("\n=== [THÍ NGHIỆM 2: TRUY VẤN ASNOTRACKING] ===");

        var noTrackingBlog = await context.Blogs
            .AsNoTracking()
            .FirstAsync(b => b.Id == blog.Id);

        Console.WriteLine($"Trạng thái với AsNoTracking: {context.Entry(noTrackingBlog).State}"); // Detached

        // 4. Thí nghiệm Eager Loading vs Split Queries
        Console.WriteLine("\n=== [THÍ NGHIỆM 3: SINGLE QUERY (MẶC ĐỊNH)] ===");

        var singleQuery = await context.Blogs
            .Include(b => b.Posts)
                .ThenInclude(p => p.Tags)
            .FirstOrDefaultAsync(b => b.Id == blog.Id);

        Console.WriteLine("\n=== [THÍ NGHIỆM 4: SPLIT QUERY (TÁCH CÂU LỆNH SQL)] ===");

        var splitQuery = await context.Blogs
            .AsSplitQuery()
            .Include(b => b.Posts)
                .ThenInclude(p => p.Tags)
            .FirstOrDefaultAsync(b => b.Id == blog.Id);

        // 5. Thí nghiệm Explicit Loading
        Console.WriteLine("\n=== [THÍ NGHIỆM 5: EXPLICIT LOADING] ===");

        var explicitBlog = await context.Blogs.FirstAsync(b => b.Id == blog.Id);

        // Chưa nạp Posts
        Console.WriteLine($"Số bài viết trước khi nạp Explicit: {explicitBlog.Posts.Count}"); // 0

        // Chủ động nạp collection Posts
        await context.Entry(explicitBlog)
            .Collection(b => b.Posts)
            .LoadAsync();

        Console.WriteLine($"Số bài viết sau khi nạp Explicit: {explicitBlog.Posts.Count}"); // 2
    }
}