using Riok.Mapperly.Abstractions;

namespace MappingLab;

// Mapperly: source generator — code map được SINH LÚC BIÊN DỊCH (xem obj/.../generated hoặc F12 vào ToSummary).
// Thiếu / thừa field → cảnh báo biên dịch (RMG012, RMG020), không đợi tới lúc chạy.
// Viết tên đầy đủ vì Mapster cũng có attribute [Mapper]
[Riok.Mapperly.Abstractions.Mapper]
public partial class EventMapperly
{
    [MapProperty(nameof(Event.Organizer) + "." + nameof(Organizer.Name), nameof(EventSummaryDto.OrganizerName))]
    [MapperIgnoreSource(nameof(Event.Description))]
    [MapperIgnoreSource(nameof(Event.OrganizerId))]
    [MapperIgnoreTarget(nameof(EventSummaryDto.MinPrice))]
    private partial EventSummaryDto MapCore(Event source);

    // Field tính toán (MinPrice) → viết tay phần đó, phần còn lại để generator lo
    public EventSummaryDto ToSummary(Event source)
        => MapCore(source) with { MinPrice = source.TicketTypes.Min(t => t.Price) };
}
