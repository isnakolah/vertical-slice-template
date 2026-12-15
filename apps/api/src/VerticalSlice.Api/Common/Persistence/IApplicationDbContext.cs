namespace VerticalSlice.Api;

/// <summary>Queries and saves the application's entities.</summary>
/// <example>
/// <code>
/// (Todo todo, TodoErrors.NotFound? error) = await dbContext.GetQueryable&lt;Todo&gt;()
///     .FirstOrErrorAsync(predicate: existing => existing.Id == request.Id, onMissing: () => new TodoErrors.NotFound(request.Id), cancellationToken: cancellationToken);
/// </code>
/// </example>
public interface IApplicationDbContext
{
    /// <summary>Returns a query over an entity's rows, without deleted rows or other organizations' rows.</summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <remarks>The entities it returns are tracked, so changes to them are written by the next save.</remarks>
    IQueryable<T> GetQueryable<T>() where T : class, IBaseEntity;

    /// <summary>Adds an entity, which is inserted by the next save.</summary>
    /// <param name="entity">The entity to add.</param>
    void Add<T>(T entity) where T : IBaseEntity;

    /// <summary>Adds several entities, which are inserted by the next save.</summary>
    /// <param name="entities">The entities to add.</param>
    void AddRange<T>(IEnumerable<T> entities) where T : IBaseEntity;

    /// <summary>Marks every column of an entity as changed.</summary>
    /// <param name="entity">The entity to update.</param>
    /// <remarks>Not needed for an entity read from <see cref="GetQueryable{T}"/>: its changes are tracked.</remarks>
    void Update<T>(T entity) where T : IBaseEntity;

    /// <summary>Marks an entity as deleted, which the next save records as a soft delete.</summary>
    /// <param name="entity">The entity to delete.</param>
    /// <remarks>Only an <see cref="IAuditableEntity{TId}"/> can be deleted: the row of any other entity is left as it is.</remarks>
    void Delete<T>(T entity) where T : IBaseEntity;

    /// <summary>Marks several entities as deleted, as <see cref="Delete{T}"/> does.</summary>
    /// <param name="entities">The entities to delete.</param>
    void RemoveRange<T>(IEnumerable<T> entities) where T : IBaseEntity;

    /// <inheritdoc cref="RemoveRange{T}(IEnumerable{T})"/>
    void RemoveRange<T>(params T[] entities) where T : IBaseEntity;

    /// <summary>Saves all changes, then publishes the events the saved entities raised.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>Throws if the database refuses the save. Handlers call <c>SaveChangesOrErrorAsync</c>, which returns an error instead.</remarks>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
