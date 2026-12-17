using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Events;

namespace VerticalSlice.Api.Features.Auth.Commands;

using EmailConfirmResendOutcome = Outcome<Done, RequestErrors.Invalid>;

/// <summary>Send a new confirmation email</summary>
/// <remarks>
/// Emails a new confirmation link to the address, if an account has it and it isn't confirmed yet, and answers 204 whether
/// or not it does, so the response never says which accounts exist. The new link replaces any sent before.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.ResendEmail)]
public sealed record EmailConfirmResendCommand(
        [FromBody] EmailAddressRequestDTO EmailAddressRequest
    ) : INotReplayableRequest, IHasRequestPromises<EmailConfirmResendCommand>
{
    // The same answer whether or not anyone has the address, so it can't be used to find out who has an account.
    public static void Promises(RequestPromises<EmailConfirmResendCommand> promises) => promises
        .Allows(Audience.Anyone)
        .Answers();
}

public sealed class EmailConfirmResendCommandHandler(
        IEventPublisher eventPublisher
    ) : IRequestHandler<EmailConfirmResendCommand, EmailConfirmResendOutcome>
{
    public async Task<EmailConfirmResendOutcome> HandleAsync(EmailConfirmResendCommand request, CancellationToken cancellationToken)
    {
        // The account is looked up in the background, so the response takes as long whether one has the address or not.
        await eventPublisher.Publish(
            new EmailConfirmationRequestedEvent(ApplicationUser.NormalizeEmail(request.EmailAddressRequest.Email.Value)),
            cancellationToken);

        return Done.Value;
    }
}
