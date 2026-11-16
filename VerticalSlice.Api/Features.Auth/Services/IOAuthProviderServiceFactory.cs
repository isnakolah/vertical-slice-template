using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

public interface IOAuthProviderServiceFactory : IDisposable
{
    IOAuthProviderService GetProviderService(OAuthProvider provider);
}
