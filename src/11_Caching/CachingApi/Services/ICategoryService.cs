using CachingApi.Models;

namespace CachingApi.Services
{
    // Kết quả xóa category: có hơn 2 khả năng nên dùng enum thay vì bool
    public enum DeleteCategoryResult
    {
        Deleted,
        NotFound,
        HasTodos
    }

    public interface ICategoryService
    {
        Task<List<Category>> GetAllAsync();

        Task<List<CategorySummary>> GetSummaryAsync();

        Task<Category> CreateAsync(Category category);

        // Quy tắc nghiệp vụ: category còn todo thì không được xóa → HasTodos
        Task<DeleteCategoryResult> DeleteAsync(int id);
    }
}
