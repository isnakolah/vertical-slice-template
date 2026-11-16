using System.Security.Claims;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api;

public interface ITokenGeneratorService
{
    /// <summary>
    /// Generates a JWT for the specified user and returns both the token and its expiration time.
    /// </summary>
    /// <param name="userId">The ID of the user for whom to generate the token.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A task that returns a tuple containing the generated JWT string and its expiration timestamp.
    /// </returns>
    Task<(string Token, DateTime ExpiresIn)> GenerateUserToken(int userId, CancellationToken cancellationToken);

    /// <summary>
    /// Generates a JWT for the specified user with OAuth provider claims and returns both the token and its expiration time.
    /// </summary>
    /// <param name="userId">The ID of the user for whom to generate the token.</param>
    /// <param name="provider">The OAuth provider used for authentication.</param>
    /// <param name="providerAccessToken">The access token from the OAuth provider (will be hashed for security).</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A task that returns a tuple containing the generated JWT string and its expiration timestamp.
    /// </returns>
    Task<(string Token, DateTime ExpiresIn)> GenerateUserToken(int userId, OAuthProvider? provider, string? providerAccessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Validates the specified JWT and returns the principal.
    /// </summary>
    /// <param name="token">The JWT to validate.</param>
    /// <returns>The <see cref="ClaimsPrincipal"/> extracted from the token if valid; otherwise throws an exception.</returns>
    ClaimsPrincipal ValidateToken(string token);
}
