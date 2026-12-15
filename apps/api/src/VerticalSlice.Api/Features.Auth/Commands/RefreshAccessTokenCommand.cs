using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.Auth.Commands;

using RefreshAccessTokenOutcome = Outcome<
    LoginResponseDTO,
    AuthErrors.RefreshTokenInvalid,
    AuthErrors.TokenSigningFailed,
    AuthErrors.SessionNotSaved,
    RequestErrors.Invalid>;

// Anonymous: the refresh token says whose session it is, and by the time it's needed the access token has expired.
/// <summary>Refresh the access token</summary>
/// <remarks>
/// Redeems the refresh token from the last login or refresh for a new access token and a new refresh token. No access token
/// is needed, so it works after that one has expired, and it's the same for someone who signed in with a provider. Each
/// refresh token works once. One that's unknown, expired, revoked or already used is a 401
/// <see cref="AuthErrors.RefreshTokenInvalid"/>: sign in again. Sending one that was already used also ends its session:
/// every refresh token issued from it since, the latest included, stops working, so a stolen copy can't keep a session
/// alive. The user's other sign-ins aren't affected.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.Refresh)]
public sealed record RefreshAccessTokenCommand(
        [FromBody] RefreshTokenRequestDTO RefreshTokenRequest
    ) : INotReplayableRequest, IControlPlaneRequest;

public sealed class RefreshAccessTokenCommandHandler(
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<RefreshAccessTokenCommand, RefreshAccessTokenOutcome>
{
    public async Task<RefreshAccessTokenOutcome> HandleAsync(
        RefreshAccessTokenCommand request, CancellationToken cancellationToken)
    {
        (RotatedRefreshToken rotated, Errors<AuthErrors.RefreshTokenInvalid, AuthErrors.RefreshTokenReused>? error) = await refreshTokenService.RotateRefreshTokenAsync(
            token: request.RefreshTokenRequest.RefreshToken,
            cancellationToken: cancellationToken);

        if (error != null)
            return error switch
            {
                AuthErrors.RefreshTokenInvalid invalid => invalid,
                AuthErrors.RefreshTokenReused => await EndReusedSessionAsync(cancellationToken),
            };

        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(
            user: rotated.User,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate => new AuthErrors.SessionNotSaved(Cause: null),
                // The user, or the refresh token being rotated, was deleted since it was read.
                PersistenceErrors.ReferenceMissing => new AuthErrors.RefreshTokenInvalid(),
                PersistenceErrors.Changed => new AuthErrors.RefreshTokenInvalid(),
                PersistenceErrors.SaveFailed saveFailed => new AuthErrors.SessionNotSaved(saveFailed.Cause),
            };

        return LoginResponseDTO.For(rotated.User, accessToken, rotated.Replacement);
    }

    /// <summary>
    /// Saves the revocations a reused token caused, and answers as for any spent token: the client whose session it was
    /// signs in again, like the thief would have to.
    /// </summary>
    private async Task<AuthErrors.RefreshTokenInvalid> EndReusedSessionAsync(CancellationToken cancellationToken)
    {
        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        // Not saved (a concurrent refresh changed the same token, say) changes nothing for this caller: the token is spent.
        if (saveError != null)
            return new AuthErrors.RefreshTokenInvalid();

        return new AuthErrors.RefreshTokenInvalid();
    }
}
