using Microsoft.EntityFrameworkCore;
using TodoApi.Data;
using TodoApi.Models;

namespace TodoApi.Services
{
    public class TodoService : ITodoService
    {
        private readonly AppDbContext _db;

        public TodoService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<TodoItem>> GetAllAsync()
        {
            return await _db.Todos.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        }

        public async Task<TodoItem?> GetByIdAsync(int id)
        {
            return await _db.Todos.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        }

        public async Task<TodoItem> CreateAsync(TodoItem todo)
        {
            // Client gửi kèm "id" thì EF INSERT đúng Id đó (trùng → 500) → luôn để database tự sinh
            todo.Id = 0;
            _db.Todos.Add(todo);
            await _db.SaveChangesAsync();
            return todo;
        }

        public async Task<bool> UpdateAsync(int id, TodoItem todo)
        {
            var existing = await _db.Todos.FindAsync(id);
            if (existing == null)
            {
                return false;
            }

            existing.Title = todo.Title;
            existing.IsDone = todo.IsDone;
            await _db.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            // Một lệnh DELETE chạy ngay, trả số dòng bị xóa
            var deleted = await _db.Todos.Where(t => t.Id == id).ExecuteDeleteAsync();
            return deleted > 0;
        }
    }
}
