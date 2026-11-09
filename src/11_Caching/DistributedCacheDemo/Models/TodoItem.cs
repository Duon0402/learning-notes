using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace DistributedCacheDemo.Models
{
    // Chép từ 08_AspNetCore_Basics — giờ là entity, EF Core map thành bảng Todos
    public class TodoItem
    {
        public int Id { get; set; }

        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        public bool IsDone { get; set; }

        // Buổi 24: nullable để các todo cũ (chưa có category) vẫn hợp lệ
        public int? CategoryId { get; set; }

        [JsonIgnore]   // không trả navigation ra JSON (tránh vòng lặp Category → Todos → Category)
        public Category? Category { get; set; }
    }
}
