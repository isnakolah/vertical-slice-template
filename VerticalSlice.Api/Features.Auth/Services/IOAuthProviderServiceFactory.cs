using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.Auth.Services;

public interface IoAuthProviderServiceFactory : IDisposable
{
    IoAuthProviderService GetProviderService(OAuthProvider provider);
}
