using System.ComponentModel.DataAnnotations;

namespace OrmWebApi.Models
{
    // Buổi 24: thêm quan hệ 1 Category - n TodoItem để có chỗ xảy ra N+1
    public class Category
    {
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        public List<TodoItem> Todos { get; set; } = new();
    }
}
