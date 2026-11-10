namespace ArchLab.Application.Events;

// Tầng Application: một use case = một class. Điều phối: lấy entity qua interface → gọi quy tắc trong Domain → lưu.
// Chỉ biết IEventRepository (interface nằm ngay ở tầng này), không biết dữ liệu thật lưu ở đâu.
public class ReserveSeatsHandler
{
    private readonly IEventRepository _events;

    public ReserveSeatsHandler(IEventRepository events)
    {
        _events = events;
    }

    // Trả số ghế còn lại; null nếu không có sự kiện
    public async Task<int?> HandleAsync(Guid eventId, int quantity)
    {
        var @event = await _events.GetAsync(eventId);
        if (@event == null) return null;
        @event.ReserveSeats(quantity);
        await _events.SaveAsync(@event);
        return @event.AvailableSeats;
    }
}
