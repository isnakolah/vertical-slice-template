using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>
/// A request only a system admin may send. <see cref="SystemAdminFilter{TRequest}"/> answers anyone else 403 before the
/// request is validated or handled.
/// </summary>
public interface ISystemAdminRequest;

/// <summary>
/// A request for something private to one user: they may read it, and so may an admin of an organization they belong to.
/// <see cref="SelfOrAdminFilter{TRequest}"/> checks it on the way in from HTTP; a handler that sends the request
/// in-process, as <c>/features/me</c> does for the caller, has decided for itself.
/// </summary>
public interface ISelfOrAdminRequest
{
    /// <summary>The user the request is about, usually from the route: not who is calling.</summary>
    ApplicationUserId UserId { get; }
}
