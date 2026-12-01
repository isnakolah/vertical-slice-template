namespace VerticalSlice.Api;

/// <summary>A request whose handler responds with <typeparamref name="TResponse"/>.</summary>
public interface IRequest<TResponse>;

/// <summary>Handles one request type. Exactly one handler must exist per request; the generator reports anything else.</summary>
public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Runs a request through the pipeline steps that apply to it, then its handler. Implementations are
/// generated, one per request: inject this interface, never the generated class.
/// </summary>
public interface IRequestPipeline<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> SendAsync(TRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// A cross-cutting step that also runs on in-process sends, unlike endpoint filters. List it in
/// <see cref="PipelineStepsAttribute"/>, and constrain its type parameters to choose which requests it wraps.
/// </summary>
public interface IPipelineStep<TRequest, TResponse>
    where TRequest : notnull
{
    Task<TResponse> HandleAsync(TRequest request, Func<CancellationToken, Task<TResponse>> next, CancellationToken cancellationToken);
}
