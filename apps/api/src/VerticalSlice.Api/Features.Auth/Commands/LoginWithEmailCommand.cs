using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.UserManagement.ViewModels;

namespace VerticalSlice.Api.Features.Auth.Commands;

using LoginWithEmailOutcome = Outcome<
    LoginResponseDTO,
    AuthErrors.InvalidCredentials,
    AuthErrors.AccountInactive,
    AuthErrors.TooManyAttempts,
    AuthErrors.TokenSigningFailed,
    AuthErrors.SessionNotSaved,
    RequestErrors.Invalid>;

/// <summary>Sign in with email and password</summary>
/// <remarks>
/// Returns an access token, a refresh token (each with its expiry) and the user. A wrong password and an unknown email are
/// the same 401 <see cref="AuthErrors.InvalidCredentials"/>, so the response never says which accounts exist. The right
/// password for an account that isn't active is a 401 <see cref="AuthErrors.AccountInactive"/>. After 5 failed sign-ins in a
/// row for one email, from any client, sign-in with it is locked, whatever the password: a 429
/// <see cref="AuthErrors.TooManyAttempts"/> with Retry-After, for 1 minute, doubling with each failure after that up to 15
/// minutes. An email with no account is locked the same way. A successful sign-in clears the count.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.Login)]
public sealed record LoginWithEmailCommand(
        [FromBody] LoginWithEmailPasswordRequestDTO LoginWithEmailPasswordRequestDTO
    ) : INotReplayableRequest, IControlPlaneRequest, IHasRequestPromises<LoginWithEmailCommand>
{
    public static void Promises(RequestPromises<LoginWithEmailCommand> it) => it
        .IsSentBy(Audience.Anyone)
        .RefusesUnknownInput<AuthErrors.InvalidCredentials>();
}

public sealed class LoginWithEmailCommandHandler(
        ITokenGeneratorService tokenGeneratorService,
        IRefreshTokenService refreshTokenService,
        IPasswordHasherService passwordHasher,
        ISignInThrottle signInThrottle,
        IApplicationDbContext dbContext
    ) : IRequestHandler<LoginWithEmailCommand, LoginWithEmailOutcome>
{
    public async Task<LoginWithEmailOutcome> HandleAsync(
        LoginWithEmailCommand request, CancellationToken cancellationToken)
    {
        LoginWithEmailPasswordRequestDTO credentials = request.LoginWithEmailPasswordRequestDTO;

        // Compared in the form registration stores, through NormalizedEmail's index: trimmed and case-insensitive,
        // whatever the database's collation.
        string email = ApplicationUser.NormalizeEmail(credentials.Email);

        // Before the password is checked, so a locked email learns nothing from the right one either.
        AuthErrors.TooManyAttempts? lockout = await signInThrottle.CheckAsync(email, cancellationToken);

        if (lockout is AuthErrors.TooManyAttempts)
            return lockout;

        // An unknown email and a wrong password are the same error, so the response never says which accounts exist.
        (ApplicationUser user, AuthErrors.InvalidCredentials? error) = await dbContext
            .GetQueryable<ApplicationUser>()
            // Its roles, for the response's Role and RoleId.
            .Include(user => user.Roles)
                .ThenInclude(userRole => userRole.Role)
            .FirstOrErrorAsync(
                predicate: user => user.NormalizedEmail == email,
                onMissing: () => new AuthErrors.InvalidCredentials(),
                cancellationToken: cancellationToken);

        // Nor does the time it takes: an unknown email costs the same hashing as a wrong password.
        if (error is AuthErrors.InvalidCredentials)
        {
            passwordHasher.SimulateVerification(credentials.Password);
            await signInThrottle.RecordFailureAsync(email, cancellationToken);
            return error;
        }

        PasswordVerification verification = passwordHasher.VerifyPassword(user.PasswordHash, credentials.Password);

        if (verification == PasswordVerification.Failed)
        {
            await signInThrottle.RecordFailureAsync(email, cancellationToken);
            return new AuthErrors.InvalidCredentials();
        }

        // Only after the password: whoever sent it owns the account, so this tells a stranger nothing. Still a failed
        // sign-in, so it counts.
        if (!user.IsActive)
        {
            await signInThrottle.RecordFailureAsync(email, cancellationToken);
            return new AuthErrors.AccountInactive();
        }

        // The only time the plaintext is at hand: upgrade a hash made at an older cost. Saved with the session below.
        if (verification == PasswordVerification.SucceededRehashNeeded)
            user.ChangePasswordHash(passwordHasher.HashPassword(credentials.Password));

        (IssuedAccessToken accessToken, AuthErrors.TokenSigningFailed? signError) = await tokenGeneratorService.GenerateUserTokenAsync(
            user: user,
            cancellationToken: cancellationToken);

        if (signError is AuthErrors.TokenSigningFailed)
            return signError;

        IssuedRefreshToken refreshToken = refreshTokenService.IssueRefreshToken(user);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                .Replace((PersistenceErrors.Duplicate duplicate) => new AuthErrors.SessionNotSaved(Cause: null))
                // The refresh token's user was deleted since it was read: there's no account to sign in to.
                .Replace((PersistenceErrors.ReferenceMissing referenceMissing) => new AuthErrors.InvalidCredentials())
                .Replace((PersistenceErrors.Changed changed) => new AuthErrors.SessionNotSaved(Cause: null))
                .Replace((PersistenceErrors.SaveFailed saveFailed) => new AuthErrors.SessionNotSaved(saveFailed.Cause))
                .PassOn<LoginWithEmailOutcome>();

        await signInThrottle.ResetAsync(email, cancellationToken);

        return LoginResponseDTO.For(user, accessToken, refreshToken);
    }
}
