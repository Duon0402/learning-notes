namespace ArchLab.Domain.Events;

// Tầng Domain (trong cùng): entity + quy tắc nghiệp vụ. Không reference project nào, không biết EF, HTTP, DI.
public class Event
{
    // private set: code bên ngoài chỉ đổi trạng thái qua method của entity → quy tắc không bị bỏ qua
    public Guid Id { get; private set; }
    public string Name { get; private set; }
    public int Capacity { get; private set; }
    public int SoldSeats { get; private set; }

    public Event(Guid id, string name, int capacity)
    {
        if (capacity <= 0)
        {
            throw new DomainException("Capacity must be positive");
        }

        Id = id;
        Name = name;
        Capacity = capacity;
    }

    public int AvailableSeats => Capacity - SoldSeats;

    public void ReserveSeats(int quantity)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Quantity must be positive");
        }

        if (quantity > AvailableSeats)
        {
            throw new DomainException($"Only {AvailableSeats} seats left");
        }

        SoldSeats += quantity;
    }
}
