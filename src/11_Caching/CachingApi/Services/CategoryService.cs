using Microsoft.Extensions.Caching.Memory;
using CachingApi.Models;
using CachingApi.Repositories;

namespace CachingApi.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly ICategoryRepository _categories;
        private readonly IUnitOfWork _unitOfWork;
        // IMemoryCache là Singleton — inject vào service Scoped thì không sao (dài vào ngắn mới là captive)
        private readonly IMemoryCache _cache;

        public CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork, IMemoryCache cache)
        {
            _categories = categories;
            _unitOfWork = unitOfWork;
            _cache = cache;
        }

        public Task<List<Category>> GetAllAsync()
        {
            return _categories.GetAllAsync();
        }

        public async Task<List<CategorySummary>> GetSummaryAsync()
        {
            // TODO (bước 3): lấy từ cache theo key CacheKeys.CategorySummary;
            // chưa có thì query bằng _categories.GetSummaryAsync() rồi lưu vào cache, hết hạn sau 60 giây.
            return await _categories.GetSummaryAsync();
        }

        public async Task<Category> CreateAsync(Category category)
        {
            category.Id = 0;
            _categories.Add(category);
            await _unitOfWork.SaveChangesAsync();
            // TODO (bước 4): dữ liệu đã đổi → xóa cache summary
            return category;
        }

        public async Task<DeleteCategoryResult> DeleteAsync(int id)
        {
            var category = await _categories.FindAsync(id);
            if (category == null)
            {
                return DeleteCategoryResult.NotFound;
            }

            // Quy tắc nghiệp vụ: category còn todo thì không được xóa
            if (await _categories.HasTodosAsync(id))
            {
                return DeleteCategoryResult.HasTodos;
            }

            _categories.Remove(category);
            await _unitOfWork.SaveChangesAsync();
            // TODO (bước 4): dữ liệu đã đổi → xóa cache summary
            return DeleteCategoryResult.Deleted;
        }
    }
}
