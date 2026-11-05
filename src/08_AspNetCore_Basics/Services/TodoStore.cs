using AspNetCoreBasics.Models;
using System.Collections.Concurrent;

namespace AspNetCoreBasics.Services
{
    public class TodoStore
    {
        private readonly ConcurrentDictionary<int, TodoItem> _todos = new();
        private int _nextId;

        public IEnumerable<TodoItem> GetAll()
        {
            return _todos.Values.OrderBy(t => t.Id);
        }

        public TodoItem? GetById(int id)
        {
            _todos.TryGetValue(id, out TodoItem? todo);
            return todo;
        }

        public TodoItem Add(TodoItem todo)
        {
            // Luôn sinh Id mới, bỏ qua Id client gửi lên
            todo.Id = Interlocked.Increment(ref _nextId);
            _todos[todo.Id] = todo;
            return todo;
        }

        public bool Update(int id, TodoItem item)
        {
            if (!_todos.TryGetValue(id, out TodoItem? existingTodo))
            {
                return false;
            }

            item.Id = id;

            // Chỉ thay khi giá trị hiện tại vẫn là existingTodo: nếu vừa bị request khác xoá thì trả false
            return _todos.TryUpdate(id, item, existingTodo);
        }

        public bool Delete(int id)
        {
            return _todos.TryRemove(id, out _);
        }
    }
}
