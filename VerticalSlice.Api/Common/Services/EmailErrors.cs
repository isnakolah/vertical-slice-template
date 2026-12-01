// What IEmailService.SendAsync can return, named once so callers can state the type: `SendEmailErrors? error = ...`.
global using SendEmailErrors = VerticalSlice.Api.Errors<
    VerticalSlice.Api.Common.Services.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.Common.Services.EmailErrors.SubjectMissing,
    VerticalSlice.Api.Common.Services.EmailErrors.NotConfigured,
    VerticalSlice.Api.Common.Services.EmailErrors.SendFailed>;

namespace VerticalSlice.Api.Common.Services;

/// <summary>Why an email wasn't sent. Only the first two are the caller's to fix; the others are logged, not shown.</summary>
public static class EmailErrors
{
    /// <summary>The recipient is empty or isn't an email address.</summary>
    public sealed record RecipientInvalid()
        : ValidationError("email.recipient_invalid", "The recipient isn't a valid email address.", "email");

    public sealed record SubjectMissing()
        : ValidationError("email.subject_missing", "An email needs a subject.");

    /// <summary>EmailSettings has no SMTP server or sender address.</summary>
    public sealed record NotConfigured()
        : UnexpectedError("email.not_configured", "Email couldn't be sent. Try again later.");

    /// <summary>The SMTP server refused or couldn't be reached. <paramref name="Cause"/> is logged, never sent.</summary>
    public sealed record SendFailed(Exception Cause)
        : UnexpectedError("email.send_failed", "Email couldn't be sent. Try again later.");
}
