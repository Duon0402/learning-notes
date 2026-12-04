using System.Collections.Concurrent;

namespace SagaLab.Orders;

public static class OrderStatus
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
}

public class OrderView
{
    public Guid OrderId { get; init; }
    public string Status { get; set; } = OrderStatus.Pending;
    public string? Reason { get; set; }
    public List<string> Timeline { get; } = [];
}

// Đơn hàng trong bộ nhớ (lab) — đủ để xem trạng thái + các bước đã đi qua
public class OrderStore
{
    private readonly ConcurrentDictionary<Guid, OrderView> _orders = new();

    public void Create(Guid orderId) => _orders[orderId] = new OrderView { OrderId = orderId, Timeline = { $"{Now()} OrderSubmitted" } };

    public OrderView? Find(Guid orderId) => _orders.GetValueOrDefault(orderId);

    public void Record(Guid orderId, string step, string? status = null, string? reason = null)
    {
        if (!_orders.TryGetValue(orderId, out var order)) return;
        lock (order)
        {
            order.Timeline.Add($"{Now()} {step}");
            if (status != null) order.Status = status;
            if (reason != null) order.Reason = reason;
        }
    }

    private static string Now() => DateTime.UtcNow.ToString("HH:mm:ss.fff");
}
