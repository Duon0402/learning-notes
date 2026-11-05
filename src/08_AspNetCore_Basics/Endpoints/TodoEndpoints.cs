using AspNetCoreBasics.Models;
using AspNetCoreBasics.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AspNetCoreBasics.Endpoints
{
    // Cùng API với TodosController nhưng viết bằng Minimal API, dùng chung TodoStore
    public static class TodoEndpoints
    {
        public static IEndpointRouteBuilder MapTodoEndpoints(this IEndpointRouteBuilder app)
        {
            var todos = app.MapGroup("/api/minimal/todos");

            todos.MapGet("/", (TodoStore store) => TypedResults.Ok(store.GetAll()));

            todos.MapGet("/{id:int}", Results<Ok<TodoItem>, NotFound> (int id, TodoStore store) =>
                store.GetById(id) is { } todo ? TypedResults.Ok(todo) : TypedResults.NotFound());

            // TodoItem (class) tự lấy từ JSON body, TodoStore (service đã đăng ký) tự lấy từ DI
            todos.MapPost("/", (TodoItem todo, TodoStore store) =>
            {
                var created = store.Add(todo);
                return TypedResults.Created($"/api/minimal/todos/{created.Id}", created);
            });

            todos.MapPut("/{id:int}", Results<NoContent, NotFound> (int id, TodoItem todo, TodoStore store) =>
                store.Update(id, todo) ? TypedResults.NoContent() : TypedResults.NotFound());

            todos.MapDelete("/{id:int}", Results<NoContent, NotFound> (int id, TodoStore store) =>
                store.Delete(id) ? TypedResults.NoContent() : TypedResults.NotFound());

            return app;
        }
    }
}
