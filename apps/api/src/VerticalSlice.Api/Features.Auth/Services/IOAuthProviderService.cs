using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>Calls one OAuth provider's API.</summary>
/// <remarks>
/// Get one from <see cref="IOAuthProviderServiceFactory"/>. A call fails when the provider refuses what was sent
/// (<see cref="AuthErrors.ProviderRejected"/>, a 401) or can't be used (<see cref="AuthErrors.ProviderUnavailable"/>, a 503).
/// </remarks>
public interface IOAuthProviderService
{
    /// <summary>Gets the provider this service calls.</summary>
    OAuthProvider Provider { get; }

    /// <summary>Exchanges an authorization code for the provider's tokens.</summary>
    /// <param name="code">The code from the provider's consent screen, with what it was requested with.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> ExchangeCodeAsync(
        OAuthCodeDTO code, CancellationToken cancellationToken);

    /// <summary>Reads the signed-in person's profile.</summary>
    /// <param name="accessToken">The provider's access token.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<OAuthUserInfo, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> GetProfileAsync(
        string accessToken, CancellationToken cancellationToken);

    /// <summary>Gets new tokens from the provider, for calling it on the user's behalf.</summary>
    /// <param name="refreshToken">The provider's refresh token.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>
    /// Not part of <c>/auth/refresh</c>, which renews this server's own session. A provider that can't refresh answers
    /// <see cref="AuthErrors.ProviderRejected"/>: the client has to sign in with it again.
    /// </remarks>
    Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken);
}
