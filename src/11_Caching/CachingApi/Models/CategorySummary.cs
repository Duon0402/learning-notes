namespace CachingApi.Models
{
    // Kết quả của endpoint thống kê: mỗi category có bao nhiêu todo, bao nhiêu đã xong
    public record CategorySummary
    {
        public int Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int Total { get; init; }
        public int Done { get; init; }
    }
}
