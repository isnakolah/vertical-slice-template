using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

public interface IOAuthProviderServiceFactory
{
    /// <summary>
    /// The provider's service, or <see cref="AuthErrors.ProviderNotSupported"/> when it's
    /// <see cref="OAuthProvider.Unknown"/>, has no service registered, or has no client ID and secret configured.
    /// </summary>
    Outcome<IOAuthProviderService, AuthErrors.ProviderNotSupported> GetProviderService(OAuthProvider provider);
}
