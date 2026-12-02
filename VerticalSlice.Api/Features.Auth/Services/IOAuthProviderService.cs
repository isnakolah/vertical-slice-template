using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>
/// One OAuth provider's API: exchanging an authorization code, reading the profile, and refreshing tokens. Each call
/// returns its value or why it failed: the provider refused what was sent (<see cref="AuthErrors.ProviderRejected"/>, a
/// 401) or couldn't be used (<see cref="AuthErrors.ProviderUnavailable"/>, a 500). Get one from
/// <see cref="IOAuthProviderServiceFactory"/>, which first checks that the provider is supported and configured.
/// </summary>
public interface IOAuthProviderService
{
    /// <summary>The provider this service calls.</summary>
    OAuthProvider Provider { get; }

    /// <summary>Exchanges an authorization code from the provider's consent screen for the provider's tokens.</summary>
    Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> ExchangeCodeAsync(
        OAuthCodeDTO code, CancellationToken cancellationToken);

    /// <summary>Reads the signed-in person's profile with the provider's access token.</summary>
    Task<Outcome<OAuthUserInfo, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> GetProfileAsync(
        string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Gets new tokens with the provider's refresh token, for calling the provider on the user's behalf. Not part of
    /// <c>/auth/refresh</c>, which renews this server's own session however the user signed in. A provider that can't refresh answers
    /// <see cref="AuthErrors.ProviderRejected"/>: the client has to sign in with it again.
    /// </summary>
    Task<Outcome<OAuthTokens, AuthErrors.ProviderRejected, AuthErrors.ProviderUnavailable>> RefreshAsync(
        string refreshToken, CancellationToken cancellationToken);
}
