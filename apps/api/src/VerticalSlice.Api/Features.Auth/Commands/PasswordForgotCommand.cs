using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.Auth.Events;

namespace VerticalSlice.Api.Features.Auth.Commands;

using PasswordForgotOutcome = Outcome<Done, RequestErrors.Invalid>;

/// <summary>Ask for a password reset email</summary>
/// <remarks>
/// Emails a link to reset the password to the address, if an account has it, and answers 204 whether or not one does, so the
/// response never says which accounts exist. The link works once, for 30 minutes, and replaces any sent before. Redeem it
/// with <see cref="PasswordResetCommand"/>.
/// </remarks>
[AllowAnonymous]
[PasswordRateLimited]
[ActionCommand(Routes.Auth.ForgotPassword)]
public sealed record PasswordForgotCommand(
        [FromBody] EmailAddressRequestDTO EmailAddressRequest
    ) : INotReplayableRequest, IHasRequestPromises<PasswordForgotCommand>
{
    public static void Promises(RequestPromises<PasswordForgotCommand> it) => it
        .IsSentBy(Audience.Anyone)
        .Answers()
            .AlikeFor(request => request.EmailAddressRequest.Email)
            .Emails(
                request => request.EmailAddressRequest.Email.Value,
                when: (request, saved) => saved.Any(ApplicationUser.WithEmail(request.EmailAddressRequest.Email.Value)));
}

public sealed class PasswordForgotCommandHandler(
        IEventPublisher eventPublisher
    ) : IRequestHandler<PasswordForgotCommand, PasswordForgotOutcome>
{
    public async Task<PasswordForgotOutcome> HandleAsync(PasswordForgotCommand request, CancellationToken cancellationToken)
    {
        // The account is looked up in the background, so the response takes as long whether one has the address or not.
        await eventPublisher.Publish(
            new PasswordResetRequestedEvent(ApplicationUser.NormalizeEmail(request.EmailAddressRequest.Email.Value)),
            cancellationToken);

        return Done.Value;
    }
}
