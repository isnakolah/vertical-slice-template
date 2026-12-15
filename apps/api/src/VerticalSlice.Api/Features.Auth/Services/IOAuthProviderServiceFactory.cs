using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>Gets the service that calls an OAuth provider.</summary>
public interface IOAuthProviderServiceFactory
{
    /// <summary>Returns the provider's service, or an error if the provider isn't supported or configured.</summary>
    /// <param name="provider">The provider to call.</param>
    Outcome<IOAuthProviderService, AuthErrors.ProviderNotSupported> GetProviderService(OAuthProvider provider);
}
