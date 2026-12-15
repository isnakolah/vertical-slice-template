namespace VerticalSlice.Api;

/// <summary>Errors about the signed-in caller themselves, shared by every feature that reads them.</summary>
public static class CurrentUserErrors
{
    /// <summary>The token is valid but its user no longer exists, such as one deleted since signing in.</summary>
    /// <param name="UserId">The ID the token carries, for logs. The client isn't shown it.</param>
    public sealed record NotFound(string UserId)
        : UnauthorizedError("current_user.not_found", "Account no longer exists")
    {
        public override string Detail => "The access token is for an account that no longer exists. Sign in with another account.";
    }
}
