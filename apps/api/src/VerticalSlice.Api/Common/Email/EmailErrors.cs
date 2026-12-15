// What IEmailService.SendAsync can return, named once so callers can state the type: `SendEmailErrors? error = ...`.
global using SendEmailErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.EmailErrors.SubjectMissing,
    VerticalSlice.Api.EmailErrors.NotConfigured,
    VerticalSlice.Api.EmailErrors.SendFailed>;

namespace VerticalSlice.Api;

/// <summary>Why an email wasn't sent. Only the first two are the caller's to fix; the others are logged, not shown.</summary>
public static class EmailErrors
{
    /// <summary>The recipient is empty or isn't an email address.</summary>
    public sealed record RecipientInvalid()
        : ValidationError("email.recipient_invalid", "The recipient is invalid", "email")
    {
        public override string Detail => "The recipient isn't a valid email address. Use one like name@example.com.";
    }

    /// <summary>The subject is empty or only spaces.</summary>
    public sealed record SubjectMissing()
        : ValidationError("email.subject_missing", "The email has no subject")
    {
        public override string Detail => "An email needs a subject. Add one and send it again.";
    }

    /// <summary>EmailSettings has no SMTP server or sender address.</summary>
    public sealed record NotConfigured()
        : UnexpectedError("email.not_configured", "Email isn't configured")
    {
        public override string Detail => "The email wasn't sent because no SMTP server is configured. Set the Email settings.";
    }

    /// <summary>The SMTP server refused or couldn't be reached.</summary>
    /// <param name="Cause">What SMTP threw. It's logged, never sent to the client.</param>
    public sealed record SendFailed(Exception Cause)
        : UnexpectedError("email.send_failed", "The email couldn't be sent", Cause)
    {
        public override string Detail => "The SMTP server refused the email or couldn't be reached. The cause says why.";
    }
}
