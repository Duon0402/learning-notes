using DistributedCacheDemo.Models;
using DistributedCacheDemo.Repositories;
using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

namespace DistributedCacheDemo.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly ICategoryRepository _categories;
        private readonly IUnitOfWork _unitOfWork;
        // IDistributedCache: chỉ biết byte[] theo key — không biết phía sau là RAM, Redis hay SQL Server
        private readonly IDistributedCache _cache;

        public CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork, IDistributedCache cache)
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
            var cached = await _cache.GetAsync(CacheKeys.CategorySummary);

            if (cached != null)
            {
                // Hit: mỗi lần deserialize ra list mới → caller sửa list không ảnh hưởng bản trong cache
                return JsonSerializer.Deserialize<List<CategorySummary>>(cached) ?? [];
            }

            // Miss (chưa có / hết hạn / vừa bị RemoveAsync): query rồi lưu lại
            var list = await _categories.GetSummaryAsync();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(list);
            await _cache.SetAsync(CacheKeys.CategorySummary, bytes, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60)
            });
            return list;
        }

        public async Task<Category> CreateAsync(Category category)
        {
            category.Id = 0;
            _categories.Add(category);
            await _unitOfWork.SaveChangesAsync();
            await _cache.RemoveAsync(CacheKeys.CategorySummary);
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
            await _cache.RemoveAsync(CacheKeys.CategorySummary);
            return DeleteCategoryResult.Deleted;
        }
    }
}
