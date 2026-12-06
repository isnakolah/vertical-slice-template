namespace VerticalSlice.Api;

public interface IApplicationDbContext
{
    IQueryable<T> GetQueryable<T>() where T : class, IBaseEntity;
    void Add<T>(T entity) where T : IBaseEntity;
    void AddRange<T>(IEnumerable<T> entities) where T : IBaseEntity;
    void Update<T>(T entity) where T : IBaseEntity;
    void Delete<T>(T entity) where T : IBaseEntity;
    void RemoveRange<T>(IEnumerable<T> entities) where T : IBaseEntity;
    void RemoveRange<T>(params T[] entities) where T : IBaseEntity;
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
