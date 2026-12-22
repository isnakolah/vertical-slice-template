// Written by VerticalSlice.EndpointWriter from TodoViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos.ViewModels;

partial record TodoViewModel
{
    /// <summary>Reads a <see cref="Todo"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Todo, TodoViewModel>> Projection =
        from => new TodoViewModel
        {
            Id = StrongIds.Encode(from.Id),
            Title = from.Title,
            Notes = from.Notes,
            Completed = from.IsCompleted,
            CompletedAt = from.CompletedOn,
            DueDate = from.DueDate,
            CreatedAt = from.CreatedOn,
            UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
            Version = from.Version,
        };

    /// <summary>Maps a <see cref="Todo"/> already in memory. Navigations it reads must be loaded.</summary>
    public static TodoViewModel From(Todo from) => new()
    {
        Id = StrongIds.Encode(from.Id),
        Title = from.Title,
        Notes = from.Notes,
        Completed = from.IsCompleted,
        CompletedAt = from.CompletedOn,
        DueDate = from.DueDate,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
        Version = from.Version,
    };
}

public static class TodoViewModelMappings
{
    extension(IQueryable<Todo> query)
    {
        /// <summary>Selects each row as a <see cref="TodoViewModel"/>, in SQL.</summary>
        public IQueryable<TodoViewModel> ProjectToTodoViewModel() => query.Select(TodoViewModel.Projection);
    }

    extension(Todo from)
    {
        /// <summary>Maps this <see cref="Todo"/> to a <see cref="TodoViewModel"/> in memory.</summary>
        public TodoViewModel ToTodoViewModel() => TodoViewModel.From(from);
    }
}
