using System.Diagnostics;
using AutoMapper;
using Mapster;
using MappingLab;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// dotnet run                     → bước 1–6
// dotnet run -c Release -- bench → bước 7: đo tốc độ (chạy Release)
if (args.FirstOrDefault() == "bench")
{
    Benchmark.Run();
    return;
}

using var loggerFactory = LoggerFactory.Create(builder => builder.AddSimpleConsole(o => o.SingleLine = true));
using var connection = LabDatabase.Open();
LabDatabase.Seed(connection);
var sample = LabDatabase.SampleEvent();

Step("1–2. AutoMapper: Map object trong bộ nhớ + AssertConfigurationIsValid", () =>
{
    var configuration = AutoMapperSetup.CreateConfiguration(loggerFactory);
    var mapper = configuration.CreateMapper();
    Console.WriteLine(mapper.Map<EventSummaryDto>(sample));
    Validate(configuration);
});

Step("3. AutoMapper: DTO có field không có nguồn (Capacity)", () =>
{
    var configuration = AutoMapperSetup.CreateConfiguration(loggerFactory);
    Console.WriteLine(configuration.CreateMapper().Map<EventCapacityDto>(sample));
});

Step("4. EF: ProjectTo (AutoMapper) và Select viết tay — xem câu SQL", () =>
{
    var configuration = AutoMapperSetup.CreateConfiguration(loggerFactory);
    using (var db = LabDatabase.CreateContext(connection, logSql: true))
    {
        Console.WriteLine("-- ProjectTo:");
        Console.WriteLine(AutoMapperSetup.ListWithProjectTo(db, configuration)[0]);
    }
    using (var db = LabDatabase.CreateContext(connection, logSql: true))
    {
        Console.WriteLine("-- Select(ManualMapping.Projection):");
        Console.WriteLine(db.Events.Select(ManualMapping.Projection).ToList()[0]);
    }
});

Step("5. EF: nạp entity rồi mới Map — quên Include", () =>
{
    var mapper = AutoMapperSetup.CreateConfiguration(loggerFactory).CreateMapper();
    using var db = LabDatabase.CreateContext(connection);

    Console.WriteLine("-- Include(TicketTypes), QUÊN Include(Organizer):");
    var events = db.Events.Include(e => e.TicketTypes).ToList();
    Try("AutoMapper", () => mapper.Map<EventSummaryDto>(events[0]));
    Try("Viết tay  ", () => events[0].ToSummary());

    db.ChangeTracker.Clear();
    Console.WriteLine("-- Không Include gì:");
    var bare = db.Events.ToList();
    Try("AutoMapper", () => mapper.Map<EventSummaryDto>(bare[0]));
});

Step("6. Mapster: không cấu hình, có cấu hình, ProjectToType", () =>
{
    Console.WriteLine("-- Adapt KHÔNG cấu hình:");
    Console.WriteLine(sample.Adapt<EventSummaryDto>());
    Console.WriteLine(sample.Adapt<EventCapacityDto>());

    var config = MapsterSetup.CreateConfig();
    Console.WriteLine("-- Adapt có cấu hình:");
    Console.WriteLine(sample.Adapt<EventSummaryDto>(config));
    using var db = LabDatabase.CreateContext(connection, logSql: true);
    Console.WriteLine("-- ProjectToType:");
    Console.WriteLine(MapsterSetup.ListWithProjectToType(db, config)[0]);
});

Step("Mapperly (đã viết sẵn) — thử xóa [MapperIgnoreTarget(MinPrice)] rồi build để thấy cảnh báo RMG012", () =>
{
    Console.WriteLine(new EventMapperly().ToSummary(sample));
});

static void Step(string title, Action action)
{
    Console.WriteLine();
    Console.WriteLine($"===== {title}");
    try
    {
        action();
    }
    catch (NotImplementedException)
    {
        Console.WriteLine("⏭ Chưa làm TODO của bước này");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"💥 {ex.GetType().Name}: {ex.Message}");
    }
}

static void Validate(MapperConfiguration configuration)
{
    try
    {
        configuration.AssertConfigurationIsValid();
        Console.WriteLine("✅ AssertConfigurationIsValid: OK");
    }
    catch (AutoMapperConfigurationException ex)
    {
        Console.WriteLine($"❌ AssertConfigurationIsValid:{Environment.NewLine}{ex.Message}");
    }
}

static void Try(string label, Func<object> map)
{
    try
    {
        Console.WriteLine($"{label}: {map()}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{label}: 💥 {ex.GetType().Name} — gốc: {ex.GetBaseException().GetType().Name}: {ex.GetBaseException().Message}");
    }
}

// Bước 7: đo thô bằng Stopwatch (không phải BenchmarkDotNet) — đủ để thấy độ lớn
static class Benchmark
{
    public static void Run()
    {
        var sample = LabDatabase.SampleEvent();
        var autoMapper = new MapperConfiguration(cfg => cfg.CreateMap<Event, EventSummaryDto>()
            .ForMember(d => d.MinPrice, o => o.MapFrom(s => s.TicketTypes.Min(t => t.Price))), LoggerFactory.Create(_ => { })).CreateMapper();
        var mapster = new TypeAdapterConfig();
        mapster.NewConfig<Event, EventSummaryDto>().Map(d => d.MinPrice, s => s.TicketTypes.Min(t => t.Price));
        mapster.Compile();
        var mapperly = new EventMapperly();

        const int count = 1_000_000;
        for (var round = 1; round <= 3; round++)
        {
            Console.WriteLine($"-- Lượt {round} (lượt đầu còn JIT, xem lượt cuối)");
            Measure("Viết tay", () => sample.ToSummary());
            Measure("Mapperly", () => mapperly.ToSummary(sample));
            Measure("Mapster", () => sample.Adapt<EventSummaryDto>(mapster));
            Measure("AutoMapper", () => autoMapper.Map<EventSummaryDto>(sample));
        }

        void Measure(string name, Func<EventSummaryDto> map)
        {
            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < count; i++)
            {
                map();
            }
            stopwatch.Stop();
            Console.WriteLine($"{name,-11} {stopwatch.ElapsedMilliseconds,5} ms / 1 triệu lần = {stopwatch.Elapsed.TotalNanoseconds / count:F0} ns / lần");
        }
    }
}
