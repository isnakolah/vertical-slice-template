using VerticalSlice.Api.Features.UserManagement.DTOs;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.Auth.DTOs;

public sealed record LoginResponseDTO
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTime RefreshTokenExpiry { get; init; }
    public UserViewModel User { get; init; } = null!;
    public DateTime AuthTokenExpiry { get; init; }
    
    /// <summary>
    /// OAuth provider refresh token, if applicable. 
    /// Allows frontend to store and use for OAuth provider token refresh.
    /// </summary>
    public string? ProviderRefreshToken { get; init; }
}
