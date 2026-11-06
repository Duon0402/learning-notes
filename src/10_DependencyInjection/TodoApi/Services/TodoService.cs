using TodoApi.Models;
using TodoApi.Repositories;

namespace TodoApi.Services
{
    // Service chỉ còn nghiệp vụ: không thấy AppDbContext, không viết LINQ của EF
    public class TodoService : ITodoService
    {
        private readonly ITodoRepository _todos;
        private readonly IUnitOfWork _unitOfWork;

        public TodoService(ITodoRepository todos, IUnitOfWork unitOfWork)
        {
            _todos = todos;
            _unitOfWork = unitOfWork;
        }

        public Task<List<TodoItem>> GetAllAsync()
        {
            return _todos.GetAllAsync();
        }

        public Task<TodoItem?> GetByIdAsync(int id)
        {
            return _todos.GetByIdAsync(id);
        }

        public async Task<TodoItem> CreateAsync(TodoItem todo)
        {
            // Client gửi kèm "id" thì EF INSERT đúng Id đó (trùng → 500) → luôn để database tự sinh
            todo.Id = 0;
            _todos.Add(todo);
            await _unitOfWork.SaveChangesAsync();
            return todo;
        }

        public async Task<bool> UpdateAsync(int id, TodoItem todo)
        {
            var existing = await _todos.FindForUpdateAsync(id);
            if (existing == null)
            {
                return false;
            }

            existing.Title = todo.Title;
            existing.IsDone = todo.IsDone;
            await _unitOfWork.SaveChangesAsync();
            return true;
        }

        public Task<bool> DeleteAsync(int id)
        {
            // Một lệnh DELETE chạy ngay, không cần SaveChanges
            return _todos.DeleteByIdAsync(id);
        }
    }
}
