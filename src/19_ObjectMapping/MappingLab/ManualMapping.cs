using System.Linq.Expressions;

namespace MappingLab;

// Mapping viết tay — mốc so sánh (giống cách TicketHub đang làm trong EventQueries)
public static class ManualMapping
{
    // Map object đã nạp trong bộ nhớ
    public static EventSummaryDto ToSummary(this Event source) => new()
    {
        Id = source.Id,
        Title = source.Title,
        Venue = source.Venue,
        StartsAt = source.StartsAt,
        Status = source.Status.ToString(),
        OrganizerName = source.Organizer.Name,
        TicketTypesCount = source.TicketTypes.Count,
        MinPrice = source.TicketTypes.Min(t => t.Price)
    };

    // Projection cho EF: Expression → EF dịch thành SQL, chỉ SELECT cột cần
    public static readonly Expression<Func<Event, EventSummaryDto>> Projection = source => new EventSummaryDto
    {
        Id = source.Id,
        Title = source.Title,
        Venue = source.Venue,
        StartsAt = source.StartsAt,
        Status = source.Status.ToString(),
        OrganizerName = source.Organizer.Name,
        TicketTypesCount = source.TicketTypes.Count,
        MinPrice = source.TicketTypes.Min(t => t.Price)
    };
}
