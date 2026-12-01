namespace VerticalSlice.Api;

public interface IHttpRequest 
    : IRequest<IResult>;

public interface IHttpRequest<TResponse>
    : IRequest<ApiResponse<TResponse>>;

public interface ICreateHttpRequest<TResponse>
    : IRequest<CreatedAtRoute<ApiResponse<TResponse>>>
    where TResponse : class;

/// <summary>
/// The paging and sorting a list query takes. It doesn't fix the response: the handler declares
/// <c>Outcome&lt;PaginatedApiResponse&lt;T&gt;, PagingErrors.CursorNotFound, ...&gt;</c>, with whatever else it can fail with.
/// </summary>
public interface ISortedPaginatedHttpRequest<TId ,out TSortBy, TResponse>
    where TSortBy : Enum
    where TResponse : class
    where TId : struct, IStronglyTypedId
{
    TId? LastId { get; }
    int? PageSize { get; }
    string? SearchTerm { get; }
    TSortBy SortBy { get; }
    bool SortDescending { get; }
}
