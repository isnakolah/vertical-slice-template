namespace VerticalSlice.Kernel;

/// <summary>A request whose handler responds with <typeparamref name="TResponse"/>.</summary>
public interface IRequest<TResponse>;

/// <summary>
/// Handles one request type. Exactly one handler must exist per request; the generator reports anything else.
/// <para>
/// A request that answers with an <see cref="IOutcome"/> is a plain record, and its handler's declaration is the
/// single source of truth for what the operation can return:
/// <code>
/// public sealed class TodoCompleteCommandHandler(...)
///     : IRequestHandler&lt;TodoCompleteCommand, Outcome&lt;TodoViewModel, TodoErrors.NotFound, PersistenceErrors.SaveFailed&gt;&gt;
/// </code>
/// The pipeline, the <c>{Request}Outcome</c> alias, the endpoint and its documented errors all derive from it. Other
/// requests still declare their response with <see cref="IRequest{TResponse}"/>.
/// </para>
/// </summary>
public interface IRequestHandler<in TRequest, TResponse>
{
    Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Runs a request through the pipeline steps that apply to it, then its handler. Implementations are
/// generated, one per request: inject this interface, never the generated class.
/// </summary>
public interface IRequestPipeline<in TRequest, TResponse>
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
