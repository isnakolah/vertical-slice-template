using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

/// <summary>
/// For an <see cref="ISelfOrAdminRequest"/> about someone else: 404 <see cref="UserErrors.NotFound"/> when the caller
/// can't see them, as for an ID that doesn't exist, and 403 <see cref="RequestErrors.Forbidden"/> when they can but
/// aren't an admin of theirs. Runs before any cached response is looked up, so one is never served to the wrong caller.
/// </summary>
[FailsWith(typeof(UserErrors.NotFound), typeof(RequestErrors.Forbidden))]
public sealed class SelfOrAdminFilter<TRequest>(
        ICurrentUserAccess access,
        ICurrentUserService currentUser
    ) : IEndpointFilter
    where TRequest : class, ISelfOrAdminRequest
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        TRequest request = context.Request<TRequest>();
        CancellationToken cancellationToken = context.HttpContext.RequestAborted;

        if (request.UserId == currentUser.UserId)
            return await next(context);

        IQueryable<ApplicationUser> visibleUsers = await access.VisibleUsersAsync(cancellationToken);

        if (!await visibleUsers.AnyAsync(user => user.Id == request.UserId, cancellationToken))
            return new UserErrors.NotFound(request.UserId).ToProblem();

        RequestErrors.Forbidden? forbidden = await access.RequireAdminOfAsync(request.UserId, cancellationToken);

        return forbidden is null
            ? await next(context)
            : forbidden.ToProblem();
    }
}
