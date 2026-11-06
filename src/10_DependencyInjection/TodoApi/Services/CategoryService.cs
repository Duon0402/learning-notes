using TodoApi.Models;
using TodoApi.Repositories;

namespace TodoApi.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly ICategoryRepository _categories;
        private readonly IUnitOfWork _unitOfWork;

        public CategoryService(ICategoryRepository categories, IUnitOfWork unitOfWork)
        {
            _categories = categories;
            _unitOfWork = unitOfWork;
        }

        public Task<List<Category>> GetAllAsync()
        {
            return _categories.GetAllAsync();
        }

        public Task<List<CategorySummary>> GetSummaryAsync()
        {
            return _categories.GetSummaryAsync();
        }

        public async Task<Category> CreateAsync(Category category)
        {
            category.Id = 0;
            _categories.Add(category);
            await _unitOfWork.SaveChangesAsync();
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
            return DeleteCategoryResult.Deleted;
        }
    }
}
