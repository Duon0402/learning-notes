using ArchLab.Application.Events;
using ArchLab.Domain.Events;
using System.Collections.Concurrent;

namespace ArchLab.Infrastructure.Persistence;

// Tầng Infrastructure: cài đặt interface do Application định nghĩa (đảo chiều phụ thuộc).
// Bài này lưu trong RAM cho gọn; TicketHub sẽ thay bằng EF Core + PostgreSQL mà Application / Domain không đổi.
public class InMemoryEventRepository : IEventRepository
{
    private readonly ConcurrentDictionary<Guid, Event> _store = new();

    public InMemoryEventRepository()
    {
        // Dữ liệu mẫu: sự kiện 100 ghế
        var demo = new Event(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Concert", 100);
        _store[demo.Id] = demo;
    }

    public Task<Event?> GetAsync(Guid id)
    {
        return Task.FromResult(_store.GetValueOrDefault(id));
    }

    public Task SaveAsync(Event @event)
    {
        _store[@event.Id] = @event;
        return Task.CompletedTask;
    }
}
