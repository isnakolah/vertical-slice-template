namespace VerticalSlice.Api;

public interface IHttpRequest 
    : IRequest<IResult>;

public interface IHttpRequest<TResponse>
    : IRequest<ApiResponse<TResponse>>;

public interface ICreateHttpRequest<TResponse>
    : IRequest<CreatedAtRoute<ApiResponse<TResponse>>>
    where TResponse : class;

public interface ISortedPaginatedHttpRequest<TId ,out TSortBy, TResponse>
    : IRequest<PaginatedApiResponse<TResponse>>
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
