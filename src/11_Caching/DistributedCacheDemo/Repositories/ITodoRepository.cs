using DistributedCacheDemo.Models;

namespace DistributedCacheDemo.Repositories
{
    // Repository riêng cho Todo, method đặt tên theo ý định — không generic, không có Save() (buổi 27)
    public interface ITodoRepository
    {
        // Chỉ đọc (AsNoTracking)
        Task<List<TodoItem>> GetAllAsync();

        // Chỉ đọc (AsNoTracking) — null = không tồn tại
        Task<TodoItem?> GetByIdAsync(int id);

        // Có tracking — dùng khi muốn sửa rồi lưu bằng IUnitOfWork
        Task<TodoItem?> FindForUpdateAsync(int id);

        void Add(TodoItem todo);

        // Lưu ý: ExecuteDeleteAsync chạy DELETE ngay, KHÔNG chờ SaveChanges → nằm ngoài Unit of Work
        Task<bool> DeleteByIdAsync(int id);
    }
}
