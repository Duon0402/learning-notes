namespace MessagingLab;

// Mô phỏng RẤT đơn giản cách RabbitMQ làm việc (không phải RabbitMQ thật — buổi #64 mới dùng RabbitMQ + MassTransit):
// - Producer KHÔNG gửi thẳng vào queue mà publish vào một EXCHANGE.
// - Exchange kiểu fanout chép message vào MỌI queue đã bind với nó (pub-sub).
// - Một queue có thể có nhiều consumer: mỗi message chỉ giao cho MỘT consumer (competing consumers, chia vòng tròn).
// - Consumer xử lý xong (ack) thì message bị XÓA khỏi queue — không đọc lại được.
public class MiniBroker
{
    private readonly Dictionary<string, Queue<string>> _queues = new();
    private readonly Dictionary<string, List<string>> _bindings = new();
    private readonly Dictionary<string, List<Action<string>>> _consumers = new();

    public void DeclareQueue(string queue)
    {
        _queues.TryAdd(queue, new Queue<string>());
        _consumers.TryAdd(queue, []);
    }

    // Nối exchange với queue: từ giờ message publish vào exchange sẽ có một bản trong queue này
    public void Bind(string exchange, string queue)
    {
        DeclareQueue(queue);
        if (!_bindings.TryGetValue(exchange, out var queues))
        {
            queues = [];
            _bindings[exchange] = queues;
        }

        queues.Add(queue);
    }

    // Publish vào exchange; trả về số queue nhận được message
    public int Publish(string exchange, string message)
    {
        if (!_bindings.TryGetValue(exchange, out var queues))
        {
            return 0;
        }

        foreach (var queue in queues)
        {
            _queues[queue].Enqueue(message);
        }

        return queues.Count;
    }

    // Đăng ký consumer cho queue (giống service bật lên và nghe queue)
    public void Subscribe(string queue, Action<string> handler)
    {
        DeclareQueue(queue);
        _consumers[queue].Add(handler);
    }

    // Gỡ consumer (giống service bị tắt / deploy lại)
    public void UnsubscribeAll(string queue) => _consumers[queue].Clear();

    public int Depth(string queue) => _queues[queue].Count;

    // Broker giao message đang chờ cho consumer; chia vòng tròn nếu có nhiều consumer.
    // Không có consumer → message NẰM CHỜ trong queue, không mất.
    public void Dispatch()
    {
        foreach (var (queue, messages) in _queues)
        {
            var consumers = _consumers[queue];
            if (consumers.Count == 0)
            {
                continue;
            }

            var next = 0;
            while (messages.Count > 0)
            {
                var message = messages.Dequeue(); // ack xong là mất khỏi queue
                consumers[next % consumers.Count](message);
                next++;
            }
        }
    }
}
