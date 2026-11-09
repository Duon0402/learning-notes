using CachingApi.Models;
using CachingApi.Repositories;
using Microsoft.Extensions.Caching.Memory;
using System.Collections.Generic;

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

        public async Task<IReadOnlyList<Category>> GetAllAsync()
        {
            var list = await _categories.GetAllAsync();
            return list.AsReadOnly();
        }

        public async Task<IReadOnlyList<CategorySummary>> GetSummaryAsync()
        {
            var list = await _cache.GetOrCreateAsync(
                CacheKeys.CategorySummary,
                async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
                    // SlidingExpiration: mỗi lần đọc gia hạn 2s; Absolute 60s làm trần an toàn
                    entry.SlidingExpiration = TimeSpan.FromSeconds(2);

                    var result = await _categories.GetSummaryAsync();
                    // Trả bản copy để cache lưu object bất biến, tránh caller sửa reference
                    return result.ToList();
                }) ?? [];

            // Trả read-only wrapper, caller không thể sửa list gốc trong cache
            return list.AsReadOnly();
        }

        public async Task<Category> CreateAsync(Category category)
        {
            category.Id = 0;
            _categories.Add(category);
            await _unitOfWork.SaveChangesAsync();
            _cache.Remove(CacheKeys.CategorySummary);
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
            _cache.Remove(CacheKeys.CategorySummary);
            return DeleteCategoryResult.Deleted;
        }
    }
}
