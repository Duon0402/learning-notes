namespace MessagingLab;

// Mô phỏng RẤT đơn giản cách Kafka làm việc (không phải Kafka thật):
// - Topic là một LOG chỉ ghi thêm vào cuối (append-only); message có số thứ tự = offset.
// - Đọc KHÔNG xóa message: message ở lại tới hết thời gian lưu (retention), ai cũng đọc lại được.
// - Mỗi consumer group tự nhớ "đã đọc tới offset nào"; group mới có thể đọc lại từ đầu (replay).
// (Kafka thật còn chia topic thành nhiều partition, trong một group mỗi partition chỉ một consumer đọc.)
public class MiniLog
{
    private readonly List<string> _log = [];
    private readonly Dictionary<string, int> _offsets = new();

    public int Append(string message)
    {
        _log.Add(message);
        return _log.Count - 1; // offset của message vừa ghi
    }

    public int Length => _log.Count;

    // Group đọc mọi message từ offset đã lưu tới cuối log, rồi lưu offset mới (commit offset)
    public IReadOnlyList<string> Poll(string group)
    {
        if (!_offsets.TryGetValue(group, out var offset))
        {
            offset = 0;
        }

        var message = _log.Skip(offset).ToList();

        _offsets[group] = _log.Count;

        return message;
    }
}
