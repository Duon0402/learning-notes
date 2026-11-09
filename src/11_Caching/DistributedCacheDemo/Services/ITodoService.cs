using DistributedCacheDemo.Models;

namespace DistributedCacheDemo.Services
{
    // Nghiệp vụ của Todo — không biết gì về HTTP (không IActionResult, không status code)
    public interface ITodoService
    {
        Task<List<TodoItem>> GetAllAsync();

        // null = không tồn tại
        Task<TodoItem?> GetByIdAsync(int id);

        // Trả về todo vừa tạo (đã có Id do database sinh)
        Task<TodoItem> CreateAsync(TodoItem todo);

        // false = không tồn tại
        Task<bool> UpdateAsync(int id, TodoItem todo);

        // false = không tồn tại
        Task<bool> DeleteAsync(int id);
    }
}
