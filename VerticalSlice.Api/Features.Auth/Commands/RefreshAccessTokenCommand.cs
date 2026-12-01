using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.Auth.Commands;

[Authorize]
[PasswordRateLimited]
[UpdateCommand(
    route: Routes.Users.RefreshAccessToken,
    summary: "Refresh JWT and refresh token",
    description: "Redeems a valid refresh token (internal or OAuth provider) to issue a new access token and rotated refresh token."
)]
public sealed record RefreshAccessTokenCommand(
        [FromBody] RefreshTokenRequestDTO RefreshTokenRequest
    ) : IHttpRequest<LoginResponseDTO>;

public sealed class RefreshAccessTokenCommandHandler(
        IoAuthProviderServiceFactory oAuthProviderServiceFactory,
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        ICurrentUserService currentUserService,
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<RefreshAccessTokenCommand, LoginResponseDTO>
{
    public async Task<ApiResponse<LoginResponseDTO>> HandleAsync(RefreshAccessTokenCommand request, CancellationToken cancellationToken)
    {
        if (currentUserService.IsOAuthBased)
        {
            return await HandleOAuthProviderRefresh(request.RefreshTokenRequest, cancellationToken);
        }

        return await HandleInternalRefresh(request.RefreshTokenRequest, cancellationToken);
    }

    private async Task<ApiResponse<LoginResponseDTO>> HandleInternalRefresh(RefreshTokenRequestDTO refreshRequest, CancellationToken cancellationToken)
    {
        var newRefreshToken = await refreshTokenService.RotateRefreshTokenAsync(
            token: refreshRequest.RefreshToken,
            userId: currentUserService.UserId,
            cancellationToken: cancellationToken
        );

        // Not this user's, expired, revoked, or already rotated: the client must sign in again.
        if (newRefreshToken is null)
        {
            return ApiResult.BadRequest<LoginResponseDTO>("Invalid or expired refresh token.");
        }

        var (newAuthToken, newTokenExpiryDate) = await tokenGeneratorService.GenerateUserToken(
            userId: currentUserService.UserId,
            cancellationToken: cancellationToken
        );

        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.Id == currentUserService.UserId, cancellationToken);

        return ApiResult.Ok(new LoginResponseDTO
        {
            AccessToken = newAuthToken,
            AuthTokenExpiry = newTokenExpiryDate,
            RefreshToken = newRefreshToken.Token,
            RefreshTokenExpiry = newRefreshToken.ExpiresAt,
            User = mapper.Map<UserViewModel>(user)
        });
    }

    private async Task<ApiResponse<LoginResponseDTO>> HandleOAuthProviderRefresh(RefreshTokenRequestDTO refreshRequest, CancellationToken cancellationToken)
    {
        var oAuthProviderService = oAuthProviderServiceFactory
            .GetProviderService(currentUserService.OAuthProvider!.Value);

        var oAuthRefreshResult = await oAuthProviderService.RefreshProviderTokenAsync(
            refreshRequest.RefreshToken
        );

        if (!oAuthRefreshResult.Success)
        {
            return ApiResult.Unauthorized<LoginResponseDTO>(oAuthRefreshResult.Error ?? "Failed to refresh OAuth provider token");
        }

        var (newAuthToken, newTokenExpiryDate) = await tokenGeneratorService.GenerateUserToken(
            userId: currentUserService.UserId,
            cancellationToken: cancellationToken
        );
        
        var newInternalRefreshToken = await refreshTokenService.GenerateRefreshTokenAsync(
            userId: currentUserService.UserId,
            cancellationToken: cancellationToken
        );

        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.Id == currentUserService.UserId, cancellationToken);

        return ApiResult.Ok(new LoginResponseDTO
        {
            AccessToken = newAuthToken,
            AuthTokenExpiry = newTokenExpiryDate,
            RefreshToken = newInternalRefreshToken.Token,
            RefreshTokenExpiry = newInternalRefreshToken.ExpiresAt,
            User = mapper.Map<UserViewModel>(user),
            ProviderRefreshToken = oAuthRefreshResult.ProviderRefreshToken ?? oAuthRefreshResult.ProviderRefreshToken
        });
    }
}
