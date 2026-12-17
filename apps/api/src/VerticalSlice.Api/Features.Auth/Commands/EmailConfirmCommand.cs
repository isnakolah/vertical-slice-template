using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.Commands;

using EmailConfirmOutcome = Outcome<
    Done,
    AuthErrors.EmailTokenInvalid,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

// Anonymous: the token says whose address it is, and the link may be opened on a device that isn't signed in.
/// <summary>Confirm an email address</summary>
/// <remarks>
/// Redeems the token from a confirmation email and marks the account's address as confirmed: 204, also when it already
/// was. Each token works once, for 24 hours, and only the newest one sent works. One that's unknown, expired, used or
/// replaced is a 400 <see cref="AuthErrors.EmailTokenInvalid"/>: ask for a new email with
/// <see cref="EmailConfirmResendCommand"/>.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.ConfirmEmail)]
public sealed record EmailConfirmCommand(
        [FromBody] EmailTokenRequestDTO EmailTokenRequest
    ) : INotReplayableRequest, IHasRequestPromises<EmailConfirmCommand>
{
    public static void Promises(RequestPromises<EmailConfirmCommand> promises) => promises
        .Allows(Audience.Anyone)
        .Refuses<AuthErrors.EmailTokenInvalid>();
}

public sealed class EmailConfirmCommandHandler(
        IEmailTokenService emailTokenService,
        IApplicationDbContext dbContext
    ) : IRequestHandler<EmailConfirmCommand, EmailConfirmOutcome>
{
    public async Task<EmailConfirmOutcome> HandleAsync(EmailConfirmCommand request, CancellationToken cancellationToken)
    {
        (ApplicationUser user, AuthErrors.EmailTokenInvalid? error) = await emailTokenService.RedeemAsync(
            token: request.EmailTokenRequest.Token.Value,
            purpose: EmailTokenPurpose.EmailConfirmation,
            onInvalid: () => new AuthErrors.EmailTokenInvalid(),
            cancellationToken: cancellationToken);

        if (error is AuthErrors.EmailTokenInvalid)
            return error;

        user.EmailVerified();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed
                .Replace((PersistenceErrors.Duplicate duplicate) => new AuthErrors.EmailTokenInvalid())
                // The user was deleted, or the token redeemed by another request, since it was read.
                .Replace((PersistenceErrors.ReferenceMissing referenceMissing) => new AuthErrors.EmailTokenInvalid())
                .Replace((PersistenceErrors.Changed changed) => new AuthErrors.EmailTokenInvalid())
                .PassOn<EmailConfirmOutcome>();

        return Done.Value;
    }
}
