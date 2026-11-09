using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace DistributedCacheDemo.Models
{
    // Buổi 24: thêm quan hệ 1 Category - n TodoItem để có chỗ xảy ra N+1
    public class Category
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [JsonIgnore]   // không nhận / trả danh sách todo lồng trong JSON của category
        public List<TodoItem> Todos { get; set; } = new();
    }
}
