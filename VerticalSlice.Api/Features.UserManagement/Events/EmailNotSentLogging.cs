using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.Events;

/// <summary>
/// How the user event handlers report an email that wasn't sent. An event has no client to answer, so the error is
/// logged with its code, and with the SMTP exception when there is one. The address isn't logged, only the user's ID.
/// </summary>
internal static class EmailNotSentLogging
{
    extension(ILogger logger)
    {
        public void LogEmailNotSent(SendEmailErrors? error, string purpose, ApplicationUserId userId)
        {
            if (error == null)
                return;

            Error specific = error switch
            {
                EmailErrors.RecipientInvalid recipientInvalid => recipientInvalid,
                EmailErrors.SubjectMissing subjectMissing => subjectMissing,
                EmailErrors.NotConfigured notConfigured => notConfigured,
                EmailErrors.SendFailed sendFailed => sendFailed,
            };

            Exception? cause = specific is EmailErrors.SendFailed failed ? failed.Cause : null;

            logger.LogError(cause, "{Purpose} for user {UserId} wasn't sent: {ErrorCode}", purpose, userId, specific.Code);
        }
    }
}
