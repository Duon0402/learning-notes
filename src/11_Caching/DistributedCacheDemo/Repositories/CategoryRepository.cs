using Microsoft.EntityFrameworkCore;
using DistributedCacheDemo.Data;
using DistributedCacheDemo.Models;

namespace DistributedCacheDemo.Repositories
{
    public class CategoryRepository : ICategoryRepository
    {
        private readonly AppDbContext _db;

        public CategoryRepository(AppDbContext db)
        {
            _db = db;
        }

        public Task<List<Category>> GetAllAsync()
        {
            return _db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
        }

        public Task<List<CategorySummary>> GetSummaryAsync()
        {
            return _db.Categories.OrderBy(c => c.Id).Select(c => new CategorySummary
            {
                Id = c.Id,
                Name = c.Name,
                Total = c.Todos.Count,
                Done = c.Todos.Count(t => t.IsDone)
            }).ToListAsync();
        }

        public async Task<Category?> FindAsync(int id)
        {
            return await _db.Categories.FindAsync(id);
        }

        public Task<bool> HasTodosAsync(int categoryId)
        {
            return _db.Todos.AnyAsync(t => t.CategoryId == categoryId);
        }

        public void Add(Category category)
        {
            _db.Categories.Add(category);
        }

        public void Remove(Category category)
        {
            _db.Categories.Remove(category);
        }
    }
}
