using System.Text;
using MessagingLab;

Console.OutputEncoding = Encoding.UTF8;

// ===== Phần 1: gọi đồng bộ — Booking chờ Notification trả lời =====
Console.WriteLine("=== 1. Đồng bộ: Booking gọi thẳng Notification ===");
var notificationUp = false; // Notification đang deploy lại
foreach (var orderId in new[] { "order-1", "order-2" })
{
    try
    {
        ConfirmOrderSync(orderId, notificationUp);
        Console.WriteLine($"  {orderId}: xác nhận xong");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"  {orderId}: LỖI — {ex.Message}");
    }
}

// ===== Phần 2: work queue — nhiều consumer chia nhau MỘT queue =====
Console.WriteLine();
Console.WriteLine("=== 2. Work queue: 2 consumer cùng nghe queue 'send-email' ===");
var broker = new MiniBroker();
broker.Bind("email-jobs", "send-email");
broker.Subscribe("send-email", m => Console.WriteLine($"  worker-A gửi {m}"));
broker.Subscribe("send-email", m => Console.WriteLine($"  worker-B gửi {m}"));
for (var i = 1; i <= 4; i++)
{
    broker.Publish("email-jobs", $"email-{i}");
}

broker.Dispatch();

// ===== Phần 3: pub-sub — mỗi service một queue riêng, cùng nhận MỌI event =====
Console.WriteLine();
Console.WriteLine("=== 3. Pub-sub: OrderConfirmed tới cả Notification và Analytics ===");
broker.Bind("order-confirmed", "notification");
broker.Bind("order-confirmed", "analytics");
broker.Subscribe("notification", m => Console.WriteLine($"  notification nhận {m}"));
broker.Subscribe("analytics", m => Console.WriteLine($"  analytics nhận {m}"));
var copies = broker.Publish("order-confirmed", "order-1");
Console.WriteLine($"  Publish order-1 → {copies} queue nhận");
broker.Dispatch();
Console.WriteLine($"  Publish vào exchange không ai bind → {broker.Publish("order-cancelled", "order-9")} queue nhận");

// ===== Phần 4: bất đồng bộ khi consumer đang tắt =====
Console.WriteLine();
Console.WriteLine("=== 4. Bất đồng bộ: Notification tắt, Booking vẫn chạy ===");
broker.UnsubscribeAll("notification");
foreach (var orderId in new[] { "order-2", "order-3", "order-4" })
{
    broker.Publish("order-confirmed", orderId);
    Console.WriteLine($"  {orderId}: xác nhận xong (Booking không chờ Notification)");
}

broker.Dispatch(); // analytics vẫn chạy nên nhận luôn
Console.WriteLine($"  Queue 'notification' đang chờ: {broker.Depth("notification")} message");
Console.WriteLine("  ... Notification bật lại:");
broker.Subscribe("notification", m => Console.WriteLine($"  notification nhận {m}"));
broker.Dispatch();
Console.WriteLine($"  Queue 'notification' còn: {broker.Depth("notification")} message (ack xong là xóa)");

// ===== Phần 5: log kiểu Kafka — đọc không xóa, group mới đọc lại từ đầu =====
Console.WriteLine();
Console.WriteLine("=== 5. Log kiểu Kafka: topic order-confirmed ===");
var topic = new MiniLog();
foreach (var orderId in new[] { "order-1", "order-2", "order-3" })
{
    topic.Append(orderId);
}

Console.WriteLine($"  notification đọc lần 1: [{string.Join(", ", topic.Poll("notification"))}]");
topic.Append("order-4");
Console.WriteLine($"  notification đọc lần 2: [{string.Join(", ", topic.Poll("notification"))}]");
Console.WriteLine($"  notification đọc lần 3: [{string.Join(", ", topic.Poll("notification"))}]");
Console.WriteLine($"  analytics (group mới) đọc: [{string.Join(", ", topic.Poll("analytics"))}]");
Console.WriteLine($"  Log vẫn còn {topic.Length} message");

static void ConfirmOrderSync(string orderId, bool notificationUp)
{
    // Lưu đơn Confirmed ... rồi gọi HTTP sang Notification và CHỜ trả lời
    if (!notificationUp)
    {
        throw new HttpRequestException($"Notification không trả lời khi gửi mail cho {orderId}");
    }
}
