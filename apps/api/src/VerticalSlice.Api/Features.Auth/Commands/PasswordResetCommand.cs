using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PasswordResetOutcome = Outcome<
    Done,
    AuthErrors.ResetTokenInvalid,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Reset the password</summary>
/// <remarks>
/// Redeems the token from a password reset email and sets the new password, held to the same rules as a new account's: 204.
/// It also signs the account out everywhere (every refresh token stops working), lifts a sign-in lockout and confirms the
/// email address. It doesn't sign in: sign in with the new password. A token that's unknown, expired, used or replaced is a
/// 400 <see cref="AuthErrors.ResetTokenInvalid"/>: ask for a new email.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.ResetPassword)]
public sealed record PasswordResetCommand(
        [FromBody] PasswordResetRequestDTO PasswordResetRequest
    ) : INotReplayableRequest, IHasRequestPromises<PasswordResetCommand>
{
    public static void Promises(RequestPromises<PasswordResetCommand> it) => it
        .IsSentBy(Audience.Anyone)
        .RefusesUnknownInput<AuthErrors.ResetTokenInvalid>();
}

public sealed class PasswordResetCommandHandler(
        IEmailTokenService emailTokenService,
        IPasswordHasherService passwordHasher,
        ISignInThrottle signInThrottle,
        IDateTimeService dateTimeService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<PasswordResetCommand, PasswordResetOutcome>
{
    public async Task<PasswordResetOutcome> HandleAsync(PasswordResetCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, AuthErrors.ResetTokenInvalid? error) = await emailTokenService.RedeemAsync(
            token: request.PasswordResetRequest.Token.Value,
            purpose: EmailTokenPurpose.PasswordReset,
            onInvalid: () => new AuthErrors.ResetTokenInvalid(),
            cancellationToken: cancellationToken);

        if (error is AuthErrors.ResetTokenInvalid)
            return error;

        user.ChangePasswordHash(passwordHasher.HashPassword(request.PasswordResetRequest.NewPassword.Value));

        // Whoever opened the link reads the inbox: that confirms the address.
        user.EmailVerified();

        // Whoever knew the old password may be signed in: every session ends.
        DateTime now = dateTimeService.UtcNow;
        ApplicationUserRefreshToken[] liveSessions = await dbContext
            .GetQueryable<ApplicationUserRefreshToken>()
            .Where(refreshToken =>
                   refreshToken.UserId == user.Id
                   && refreshToken.RevokedAt == null
                   && refreshToken.ExpiresAt > now)
            .ToArrayAsync(cancellationToken);

        foreach (ApplicationUserRefreshToken refreshToken in liveSessions)
            refreshToken.Revoke(now);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                .Replace((PersistenceErrors.Duplicate duplicate) => new AuthErrors.ResetTokenInvalid())
                // The user was deleted, or the token redeemed by another request, since it was read.
                .Replace((PersistenceErrors.ReferenceMissing referenceMissing) => new AuthErrors.ResetTokenInvalid())
                .Replace((PersistenceErrors.Changed changed) => new AuthErrors.ResetTokenInvalid())
                .PassOn<PasswordResetOutcome>();

        // After the save: a lockout lifted for a password that didn't change would only help a guesser.
        await signInThrottle.ResetAsync(user.NormalizedEmail, cancellationToken);

        return Done.Value;
    }
}
