using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

/// <summary>Resolves a provider's service from DI, where each is registered keyed by its <see cref="OAuthProvider"/>.</summary>
public sealed class OAuthProviderServiceFactory(
        IServiceProvider serviceProvider,
        IConfiguration configuration
    ) : IOAuthProviderServiceFactory
{
    public Outcome<IOAuthProviderService, AuthErrors.ProviderNotSupported> GetProviderService(OAuthProvider provider)
    {
        if (provider == OAuthProvider.Unknown || OAuthClientCredentials.From(configuration, provider) is null)
            return new AuthErrors.ProviderNotSupported(provider);

        // Null, not an exception, when no service is registered for the key.
        IOAuthProviderService? service = serviceProvider.GetKeyedService<IOAuthProviderService>(provider);

        if (service is null)
            return new AuthErrors.ProviderNotSupported(provider);

        return service;
    }
}
