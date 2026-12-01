namespace VerticalSlice.Api;

/// <summary>Errors about the signed-in caller themselves, shared by every feature that reads them.</summary>
public static class CurrentUserErrors
{
    /// <summary>The token is valid but its user no longer exists, such as one deleted since signing in.</summary>
    public sealed record NotFound(string UserId)
        : UnauthorizedError("current_user.not_found", "Your account no longer exists. Sign in again.");
}
