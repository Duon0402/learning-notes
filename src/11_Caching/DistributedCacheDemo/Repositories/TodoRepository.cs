using Microsoft.EntityFrameworkCore;
using DistributedCacheDemo.Data;
using DistributedCacheDemo.Models;

namespace DistributedCacheDemo.Repositories
{
    // Bên trong repository dùng thoải mái API của EF: AsNoTracking, FindAsync, ExecuteDeleteAsync...
    public class TodoRepository : ITodoRepository
    {
        private readonly AppDbContext _db;

        public TodoRepository(AppDbContext db)
        {
            _db = db;
        }

        public Task<List<TodoItem>> GetAllAsync()
        {
            return _db.Todos.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        }

        public Task<TodoItem?> GetByIdAsync(int id)
        {
            return _db.Todos.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        }

        public async Task<TodoItem?> FindForUpdateAsync(int id)
        {
            return await _db.Todos.FindAsync(id);
        }

        public void Add(TodoItem todo)
        {
            _db.Todos.Add(todo);
        }

        public async Task<bool> DeleteByIdAsync(int id)
        {
            var deleted = await _db.Todos.Where(t => t.Id == id).ExecuteDeleteAsync();
            return deleted > 0;
        }
    }
}
