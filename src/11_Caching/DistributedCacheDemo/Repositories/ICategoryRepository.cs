using DistributedCacheDemo.Models;

namespace DistributedCacheDemo.Repositories
{
    public interface ICategoryRepository
    {
        // Chỉ đọc (AsNoTracking)
        Task<List<Category>> GetAllAsync();

        // Projection một query — service không cần biết cách đếm
        Task<List<CategorySummary>> GetSummaryAsync();

        // Có tracking — dùng khi muốn xóa / sửa
        Task<Category?> FindAsync(int id);

        // Ý định rõ ràng, bên trong là một câu EXISTS
        Task<bool> HasTodosAsync(int categoryId);

        void Add(Category category);

        void Remove(Category category);
    }
}
