using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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
        IOAuthProviderServiceFactory oAuthProviderServiceFactory,
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        ICurrentUserService currentUserService,
        IApplicationDbContext dbContext,
        IMapper mapper
    ) : IHttpRequestHandler<RefreshAccessTokenCommand, LoginResponseDTO>
{
    public async Task<ApiResponse<LoginResponseDTO>> Handle(RefreshAccessTokenCommand request, CancellationToken cancellationToken)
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
            userId: currentUserService.UserID,
            cancellationToken: cancellationToken
        );

        var (newAuthToken, newTokenExpiryDate) = await tokenGeneratorService.GenerateUserToken(
            userId: currentUserService.UserID,
            cancellationToken: cancellationToken
        );

        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.ID == currentUserService.UserID, cancellationToken);

        return ApiResult.Ok(new LoginResponseDTO
        {
            AccessToken = newAuthToken,
            AuthTokenExpiry = newTokenExpiryDate,
            RefreshToken = newRefreshToken.Token,
            RefreshTokenExpiry = newRefreshToken.ExpiresAt,
            User = mapper.Map<UserGetDTO>(user)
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
            userId: currentUserService.UserID,
            cancellationToken: cancellationToken
        );
        
        var newInternalRefreshToken = await refreshTokenService.GenerateRefreshTokenAsync(
            userId: currentUserService.UserID,
            cancellationToken: cancellationToken
        );

        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .FirstAsync(user => user.ID == currentUserService.UserID, cancellationToken);

        return ApiResult.Ok(new LoginResponseDTO
        {
            AccessToken = newAuthToken,
            AuthTokenExpiry = newTokenExpiryDate,
            RefreshToken = newInternalRefreshToken.Token,
            RefreshTokenExpiry = newInternalRefreshToken.ExpiresAt,
            User = mapper.Map<UserGetDTO>(user),
            ProviderRefreshToken = oAuthRefreshResult.ProviderRefreshToken ?? oAuthRefreshResult.ProviderRefreshToken
        });
    }
}

public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshAccessTokenCommand>
{
    public RefreshTokenCommandValidator(IApplicationDbContext dbContext, IDateTimeService dateTimeService, ICurrentUserService currentUserService)
    {
        RuleFor(command => command.RefreshTokenRequest.RefreshToken)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Refresh token must not be empty")
            .MustAsync(async (token, cancellation) =>
            {
                var tokenHash = RefreshTokenService.ComputeSha256Hash(token);

                return await dbContext
                    .GetQueryable<ApplicationUserRefreshToken>()
                    .AnyAsync(refreshToken => 
                        refreshToken.TokenHash == tokenHash
                        && refreshToken.UserId == currentUserService.UserID
                        && refreshToken.RevokedAt == null
                        && refreshToken.ExpiresAt > dateTimeService.UtcNow,
                        cancellation);
            }).WithMessage("Invalid refresh token");
    }
}
