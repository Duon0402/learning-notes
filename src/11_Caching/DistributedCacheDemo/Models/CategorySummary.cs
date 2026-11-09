namespace DistributedCacheDemo.Models
{
    // Kết quả của endpoint thống kê: mỗi category có bao nhiêu todo, bao nhiêu đã xong
    public record CategorySummary
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Total { get; set; }
        public int Done { get; set; }
    }
}
