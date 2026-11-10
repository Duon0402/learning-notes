using ArchLab.Domain.Events;

namespace ArchLab.Application.Events;

public interface IEventRepository
{
    Task<Event?> GetAsync(Guid id);
    Task SaveAsync(Event @event);
}
