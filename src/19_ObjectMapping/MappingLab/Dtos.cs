namespace MappingLab;

// DTO trả cho danh sách sự kiện. Tên đặt theo quy ước của AutoMapper / Mapster để thấy "tự map":
//   OrganizerName    ← Organizer.Name          (flattening: ghép tên navigation + tên property)
//   TicketTypesCount ← TicketTypes.Count       (flattening tới property Count của List)
//   Status (string)  ← Status (enum)           (tự đổi enum → chuỗi)
//   MinPrice         ← không có gì cùng tên    → phải cấu hình tay
public record EventSummaryDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public string Venue { get; init; } = "";
    public DateTime StartsAt { get; init; }
    public string Status { get; init; } = "";
    public string OrganizerName { get; init; } = "";
    public int TicketTypesCount { get; init; }
    public decimal MinPrice { get; init; }
}

// Bước 3: DTO có field mà entity KHÔNG có nguồn tương ứng
public record EventCapacityDto
{
    public Guid Id { get; init; }
    public string Title { get; init; } = "";
    public int Capacity { get; init; }
}
