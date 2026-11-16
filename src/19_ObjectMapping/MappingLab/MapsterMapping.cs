using Mapster;

namespace MappingLab;

public static class MapsterSetup
{
    // Mapster chạy được KHÔNG cần cấu hình (ev.Adapt<EventSummaryDto>()) — cấu hình chỉ cho phần không tự đoán được
    public static TypeAdapterConfig CreateConfig()
    {
        var config = new TypeAdapterConfig { RequireDestinationMemberSource = true };
        config.NewConfig<Event, EventSummaryDto>()
            .Map(d => d.MinPrice, s => s.TicketTypes.Min(t => t.Price));
        config.Compile();
        return config;
    }

    public static List<EventSummaryDto> ListWithProjectToType(LabDbContext db, TypeAdapterConfig config)
    {
        return db.Events.ProjectToType<EventSummaryDto>(config).ToList();
    }
}
