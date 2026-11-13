using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MappingLab;

// Entity giống TicketHub (rút gọn): sự kiện, ban tổ chức, hạng vé
public enum EventStatus
{
    Draft,
    Published,
    Cancelled
}

public class Organizer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public class TicketType
{
    public int Id { get; set; }
    public Guid EventId { get; set; }
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int Quantity { get; set; }
}

public class Event
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Venue { get; set; } = "";
    // Cột nặng, danh sách không cần → xem câu SQL có đọc nó không
    public string Description { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public EventStatus Status { get; set; }
    public int OrganizerId { get; set; }
    public Organizer Organizer { get; set; } = null!;
    public List<TicketType> TicketTypes { get; set; } = [];
}

public class LabDbContext(DbContextOptions<LabDbContext> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Organizer> Organizers => Set<Organizer>();

    // SQLite không có kiểu decimal → lưu dạng số thực để MIN() chạy trong SQL
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<TicketType>().Property(t => t.Price).HasConversion<double>();
}

public static class LabDatabase
{
    // SQLite trong RAM: sống tới khi đóng connection → mỗi lần chạy là dữ liệu mới
    public static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    // logSql = true → in câu SELECT EF gửi xuống DB
    public static LabDbContext CreateContext(SqliteConnection connection, bool logSql = false)
    {
        var builder = new DbContextOptionsBuilder<LabDbContext>().UseSqlite(connection);
        if (logSql)
        {
            builder.LogTo(message =>
            {
                if (message.Contains("SELECT"))
                {
                    Console.WriteLine(string.Join(Environment.NewLine, message.Split(Environment.NewLine).Skip(1)));
                }
            }, Microsoft.Extensions.Logging.LogLevel.Information);
        }
        return new LabDbContext(builder.Options);
    }

    public static void Seed(SqliteConnection connection)
    {
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        db.Organizers.Add(new Organizer { Id = 1, Name = "Nhà hát Lớn" });
        db.Events.Add(new Event
        {
            Id = Guid.Parse("01a1d3ad-1d0d-7023-a83e-923438089302"),
            Title = "Concert mùa đông",
            Venue = "Hà Nội",
            Description = new string('x', 5000),
            StartsAt = new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc),
            Status = EventStatus.Published,
            OrganizerId = 1,
            TicketTypes =
            [
                new TicketType { Name = "VIP", Price = 500000, Quantity = 100 },
                new TicketType { Name = "Thường", Price = 200000, Quantity = 300 }
            ]
        });
        db.SaveChanges();
    }

    // Một sự kiện trong bộ nhớ (đã có Organizer + TicketTypes) cho các bước không cần DB
    public static Event SampleEvent() => new()
    {
        Id = Guid.Parse("01a1d3ad-1d0d-7023-a83e-923438089302"),
        Title = "Concert mùa đông",
        Venue = "Hà Nội",
        StartsAt = new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc),
        Status = EventStatus.Published,
        OrganizerId = 1,
        Organizer = new Organizer { Id = 1, Name = "Nhà hát Lớn" },
        TicketTypes =
        [
            new TicketType { Id = 1, Name = "VIP", Price = 500000, Quantity = 100 },
            new TicketType { Id = 2, Name = "Thường", Price = 200000, Quantity = 300 }
        ]
    };
}
