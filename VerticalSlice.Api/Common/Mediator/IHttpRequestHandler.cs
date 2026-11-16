namespace VerticalSlice.Api;

public interface IHttpRequestHandler<in TRequest>
    : IRequestHandler<TRequest, IResult>
    where TRequest : IRequest<IResult>;

public interface ICreateHttpRequestHandler<in TRequest, TResponse>
    : IRequestHandler<TRequest, CreatedAtRoute<ApiResponse<TResponse>>>
    where TRequest : ICreateHttpRequest<TResponse>
    where TResponse : class;

public interface IHttpRequestHandler<in TRequest, TResponse>
    : IRequestHandler<TRequest, ApiResponse<TResponse>>
    where TRequest : IRequest<ApiResponse<TResponse>>;

public interface IIdempotentHttpRequestHandler<in TRequest>
    : IRequestHandler<TRequest>
    where TRequest : IRequest;

public interface IIdempotentHttpRequestHandler<in TRequest, TResponse>
    : IRequestHandler<TRequest, ApiResponse<TResponse>>
    where TRequest : IRequest<ApiResponse<TResponse>>;

public interface ISortedPaginatedHttpRequestHandler<in TRequest, TResponse>
    : IRequestHandler<TRequest,PaginatedApiResponse<TResponse>>
    where TRequest : IRequest<PaginatedApiResponse<TResponse>>
    where TResponse : class;