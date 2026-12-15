namespace VerticalSlice.Api;

/// <summary>Answers 403 <see cref="RequestErrors.Forbidden"/> for an <see cref="ISystemAdminRequest"/> from anyone but a system admin.</summary>
/// <param name="access">Says whether the caller is a system admin.</param>
[FailsWith(typeof(RequestErrors.Forbidden))]
public sealed class SystemAdminFilter<TRequest>(
        ICurrentUserAccess access
    ) : IEndpointFilter
    where TRequest : ISystemAdminRequest
{
    /// <inheritdoc/>
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        RequestErrors.Forbidden? forbidden = await access.RequireSystemAdminAsync(context.HttpContext.RequestAborted);

        return forbidden is null
            ? await next(context)
            : forbidden.ToProblem();
    }
}
