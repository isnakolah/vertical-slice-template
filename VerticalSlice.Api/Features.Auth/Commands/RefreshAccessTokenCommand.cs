using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.Auth.Services.Models;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.AspNetCore.Mvc;

using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Features.Auth.Commands;

using RefreshAccessTokenOutcome = Outcome<
    LoginResponseDTO,
    AuthErrors.RefreshTokenInvalid,
    CurrentUserErrors.NotFound,
    AuthErrors.ProviderRejected,
    AuthErrors.ProviderUnavailable,
    AuthErrors.TokenSigningFailed,
    AuthErrors.SessionNotSaved,
    RequestErrors.Invalid>;

[Authorize]
[PasswordRateLimited]
[UpdateCommand(
    route: Routes.Users.RefreshAccessToken,
    summary: "Refresh JWT and refresh token",
    description: "Redeems a valid refresh token (internal or OAuth provider) to issue a new access token and rotated refresh token."
)]
public sealed record RefreshAccessTokenCommand(
        [FromBody] RefreshTokenRequestDTO RefreshTokenRequest
    );

public sealed class RefreshAccessTokenCommandHandler(
        IOAuthProviderServiceFactory oAuthProviderServiceFactory,
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        ICurrentUserService currentUserService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<RefreshAccessTokenCommand, RefreshAccessTokenOutcome>
{
    public async Task<RefreshAccessTokenOutcome> HandleAsync(
        RefreshAccessTokenCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, CurrentUserErrors.NotFound? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            // Its roles, for the response's Role and RoleId.
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: existing => existing.Id == currentUserService.UserId,
                onMissing: () => new CurrentUserErrors.NotFound(currentUserService.UserId.ToString()),
                cancellationToken: cancellationToken);

        if (error is CurrentUserErrors.NotFound)
            return error;

        // A user who signed in with a provider sends the provider's refresh token; anyone else sends ours.
        if (currentUserService.OAuthProvider is OAuthProvider provider)
            return await RefreshWithProviderAsync(user, provider, request.RefreshTokenRequest.RefreshToken, cancellationToken);

        return await RefreshInternalAsync(user, request.RefreshTokenRequest.RefreshToken, cancellationToken);
    }

    private async Task<RefreshAccessTokenOutcome> RefreshInternalAsync(
        ApplicationUser user, string refreshToken, CancellationToken cancellationToken)
    {
        // Not this user's, expired, revoked, or already rotated: the client must sign in again.
        (IssuedRefreshToken newRefreshToken, AuthErrors.RefreshTokenInvalid? error) = await refreshTokenService.RotateRefreshTokenAsync(
            token: refreshToken,
            user: user,
            cancellationToken: cancellationToken);

        if (error is AuthErrors.RefreshTokenInvalid)
            return error;

        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(
            user: user,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate => new AuthErrors.SessionNotSaved(Cause: null),
                // The user was deleted since the token was read.
                PersistenceErrors.ReferenceMissing => new CurrentUserErrors.NotFound(user.Id.ToString()),
                // The refresh token being rotated was deleted since it was read.
                PersistenceErrors.Changed => new AuthErrors.RefreshTokenInvalid(),
                PersistenceErrors.SaveFailed saveFailed => new AuthErrors.SessionNotSaved(saveFailed.Cause),
            };

        return new LoginResponseDTO
        {
            AccessToken = accessToken.Token,
            AuthTokenExpiry = accessToken.ExpiresAt,
            RefreshToken = newRefreshToken.Token,
            RefreshTokenExpiry = newRefreshToken.ExpiresAt,
            User = user.ToUserViewModel()
        };
    }

    private async Task<RefreshAccessTokenOutcome> RefreshWithProviderAsync(
        ApplicationUser user, OAuthProvider provider, string providerRefreshToken, CancellationToken cancellationToken)
    {
        (IOAuthProviderService providerService, AuthErrors.ProviderNotSupported? error) = oAuthProviderServiceFactory
            .GetProviderService(provider);

        // The provider comes from the token this server signed, not from the client: it was supported at sign-in, and
        // isn't now because the server's configuration changed. Not the client's to fix.
        if (error is AuthErrors.ProviderNotSupported)
            return new AuthErrors.ProviderUnavailable(provider, Cause: null);

        (OAuthTokens providerTokens, OAuthProviderErrors? refreshError) = await providerService.RefreshAsync(
            refreshToken: providerRefreshToken,
            cancellationToken: cancellationToken);

        if (refreshError != null)
            return refreshError switch
            {
                AuthErrors.ProviderRejected rejected => rejected,
                AuthErrors.ProviderUnavailable unavailable => unavailable,
            };

        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(
            user: user,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        IssuedRefreshToken newRefreshToken = refreshTokenService.IssueRefreshToken(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.ReferenceMissing => new CurrentUserErrors.NotFound(user.Id.ToString()),
                PersistenceErrors.Changed => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.SaveFailed saveFailed => new AuthErrors.SessionNotSaved(saveFailed.Cause),
            };

        return new LoginResponseDTO
        {
            AccessToken = accessToken.Token,
            AuthTokenExpiry = accessToken.ExpiresAt,
            RefreshToken = newRefreshToken.Token,
            RefreshTokenExpiry = newRefreshToken.ExpiresAt,
            User = user.ToUserViewModel(),
            ProviderRefreshToken = providerTokens.RefreshToken
        };
    }
}
