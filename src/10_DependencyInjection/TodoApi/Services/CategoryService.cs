using Microsoft.EntityFrameworkCore;
using TodoApi.Data;
using TodoApi.Models;

namespace TodoApi.Services
{
    public class CategoryService : ICategoryService
    {
        private readonly AppDbContext _db;

        public CategoryService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<Category>> GetAllAsync()
        {
            return await _db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
        }

        // Projection → một query (mục 09)
        public async Task<List<CategorySummary>> GetSummaryAsync()
        {
            return await _db.Categories.OrderBy(c => c.Id).Select(c => new CategorySummary
            {
                Id = c.Id,
                Name = c.Name,
                Total = c.Todos.Count,
                Done = c.Todos.Count(t => t.IsDone)
            }).ToListAsync();
        }

        public async Task<Category> CreateAsync(Category category)
        {
            category.Id = 0;
            _db.Categories.Add(category);
            await _db.SaveChangesAsync();
            return category;
        }

        public async Task<DeleteCategoryResult> DeleteAsync(int id)
        {
            var category = await _db.Categories.FindAsync(id);
            if (category == null)
            {
                return DeleteCategoryResult.NotFound;
            }

            // Quy tắc nghiệp vụ: category còn todo thì không được xóa
            var hasTodos = await _db.Todos.AnyAsync(t => t.CategoryId == id);
            if (hasTodos)
            {
                return DeleteCategoryResult.HasTodos;
            }

            _db.Categories.Remove(category);
            await _db.SaveChangesAsync();
            return DeleteCategoryResult.Deleted;
        }
    }
}
