using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

public sealed class OAuthProviderServiceFactory : IOAuthProviderServiceFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly Lazy<HashSet<OAuthProvider>> _supportedProviders;
    private bool _disposed;

    public OAuthProviderServiceFactory(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _supportedProviders = new Lazy<HashSet<OAuthProvider>>(DiscoverSupportedProviders);
    }

    public IOAuthProviderService GetProviderService(OAuthProvider provider)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(OAuthProviderServiceFactory));
        }

        if (provider == OAuthProvider.Unknown)
        {
            throw new ArgumentException("Cannot create service for unknown OAuth provider", nameof(provider));
        }

        if (!IsSupported(provider))
        {
            throw new NotSupportedException($"OAuth provider '{provider}' is not configured or registered");
        }

        // Always resolve from DI container to respect service lifetimes
        return ResolveService(provider);
    }

    private bool IsSupported(OAuthProvider provider)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(OAuthProviderServiceFactory));
        }
        
        return provider != OAuthProvider.Unknown && _supportedProviders.Value.Contains(provider);
    }

    private HashSet<OAuthProvider> DiscoverSupportedProviders()
    {
        var supported = new HashSet<OAuthProvider>();
        
        foreach (var provider in Enum.GetValues<OAuthProvider>())
        {
            if (provider == OAuthProvider.Unknown) continue;
            
            try
            {
                var service = _serviceProvider.GetKeyedService<IOAuthProviderService>(provider);
                if (service != null)
                {
                    supported.Add(provider);
                }
            }
            catch (InvalidOperationException)
            {
                // Provider not registered - this is expected for optional providers
            }
            catch (Exception ex)
            {
                // Log unexpected errors but don't fail the entire discovery
                // In a real app, you'd inject ILogger and log this
                System.Diagnostics.Debug.WriteLine($"Unexpected error discovering OAuth provider {provider}: {ex.Message}");
            }
        }
        
        return supported;
    }

    private IOAuthProviderService ResolveService(OAuthProvider provider)
    {
        try
        {
            return _serviceProvider.GetRequiredKeyedService<IOAuthProviderService>(provider);
        }
        catch (InvalidOperationException ex)
        {
            throw new NotSupportedException($"OAuth provider '{provider}' is not configured or registered", ex);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        
        // Don't dispose services - let the DI container handle that
        // Only clean up our own resources
        _disposed = true;
    }
}