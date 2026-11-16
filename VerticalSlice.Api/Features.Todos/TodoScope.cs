using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos;

internal static class TodoScope
{
    /// <summary>The todos the current user can see: those in organizations they're an active member of.</summary>
    public static IQueryable<Todo> VisibleTodos(this IApplicationDbContext dbContext, ICurrentUserService currentUser)
    {
        var organizations = dbContext.OrganizationsOf(currentUser.UserID);

        return dbContext
            .GetQueryable<Todo>()
            .Where(todo => organizations.Contains(todo.OrganizationID));
    }
}
