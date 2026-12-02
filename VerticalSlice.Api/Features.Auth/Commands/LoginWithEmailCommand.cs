using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Events;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Features.Auth.Commands;

using LoginWithEmailOutcome = Outcome<
    LoginResponseDTO,
    AuthErrors.InvalidCredentials,
    AuthErrors.AccountInactive,
    AuthErrors.TokenSigningFailed,
    AuthErrors.SessionNotSaved,
    RequestErrors.Invalid>;

[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(
    route: Routes.Auth.Login,
    summary: "Sign in with email and password",
    description: "Returns an access token, a refresh token (each with its expiry) and the user. A wrong password and an unknown email are the same 401 auth.invalid_credentials, so the response never says which accounts exist. The right password for an account that isn't active is a 401 auth.account_inactive."
)]
public sealed record LoginWithEmailCommand(
        [FromBody] LoginWithEmailPasswordRequestDTO LoginWithEmailPasswordRequestDTO
    ) : INotReplayableRequest;

public sealed class LoginWithEmailCommandHandler(
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        IPasswordHasherService passwordHasher,
        IApplicationDbContext dbContext,
        IEventPublisher publisher
    ) : IRequestHandler<LoginWithEmailCommand, LoginWithEmailOutcome>
{
    public async Task<LoginWithEmailOutcome> HandleAsync(
        LoginWithEmailCommand request, CancellationToken cancellationToken)
    {
        LoginWithEmailPasswordRequestDTO credentials = request.LoginWithEmailPasswordRequestDTO;

        // An unknown email and a wrong password are the same error, so the response never says which accounts exist.
        (ApplicationUser user, AuthErrors.InvalidCredentials? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            // Its roles, for the response's Role and RoleId.
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: user => user.Email == credentials.Email,
                onMissing: () => new AuthErrors.InvalidCredentials(),
                cancellationToken: cancellationToken);

        if (error is AuthErrors.InvalidCredentials)
            return error;

        if (!passwordHasher.VerifyPassword(user.PasswordHash, credentials.Password))
            return new AuthErrors.InvalidCredentials();

        // Only after the password: whoever sent it owns the account, so this tells a stranger nothing.
        if (!user.IsActive)
            return new AuthErrors.AccountInactive();

        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(
            user: user,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        IssuedRefreshToken refreshToken = refreshTokenService.IssueRefreshToken(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError != null)
            return saveError switch
            {
                PersistenceErrors.Duplicate => new AuthErrors.SessionNotSaved(Cause: null),
                // The refresh token's user was deleted since it was read: there's no account to sign in to.
                PersistenceErrors.ReferenceMissing => new AuthErrors.InvalidCredentials(),
                PersistenceErrors.Changed => new AuthErrors.SessionNotSaved(Cause: null),
                PersistenceErrors.SaveFailed saveFailed => new AuthErrors.SessionNotSaved(saveFailed.Cause),
            };

        // Loads the user's features into the cache, so their first requests are fast.
        await publisher.Publish(new WarmApplicationUserFeaturesEvent(user), cancellationToken);

        return LoginResponseDTO.For(user, accessToken, refreshToken);
    }
}
