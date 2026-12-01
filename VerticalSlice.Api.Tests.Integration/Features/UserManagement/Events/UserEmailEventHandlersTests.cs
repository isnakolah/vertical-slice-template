using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Events;
// The app's global alias for what IEmailService.SendAsync returns; global aliases don't cross assemblies.
using SendEmailErrors = VerticalSlice.Api.Errors<
    VerticalSlice.Api.Common.Services.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.Common.Services.EmailErrors.SubjectMissing,
    VerticalSlice.Api.Common.Services.EmailErrors.NotConfigured,
    VerticalSlice.Api.Common.Services.EmailErrors.SendFailed>;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Events;

/// <summary>
/// The user event handlers have no client to answer: an email that isn't sent, or a user deleted before the handler
/// ran, is logged with its error code instead of thrown. Run without the web host, with a fake email service.
/// </summary>
public class UserEmailEventHandlersTests
{
    [Fact(DisplayName = "SendEmailWhenUserActivatedEvent: an SMTP failure is logged as an error with its code and cause")]
    public async Task Activated_SendFailed_LogsErrorWithCause()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemory();
        ApplicationUser user = await Stored(dbContext);
        InvalidOperationException cause = new InvalidOperationException("SMTP refused");
        FakeEmailService email = new FakeEmailService(new EmailErrors.SendFailed(new System.Net.Mail.SmtpException("refused", cause)));
        RecordingLogger<SendEmailWhenUserActivatedEvent> logger = new RecordingLogger<SendEmailWhenUserActivatedEvent>();

        await new SendEmailWhenUserActivatedEvent(dbContext, email, logger).Handle(new UserActivatedEvent(user), CancellationToken.None);

        email.Sent.Should().Equal(user.Email);
        RecordingLogger<SendEmailWhenUserActivatedEvent>.Entry entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Contain("email.send_failed").And.Contain(user.Id.ToString()).And.NotContain(user.Email);
        entry.Exception.Should().BeOfType<System.Net.Mail.SmtpException>().Which.InnerException.Should().BeSameAs(cause);
    }

    [Fact(DisplayName = "SendEmailWhenUserActivatedEvent: a user deleted before the handler ran is logged, and no email is sent")]
    public async Task Activated_UserGone_LogsWarningAndSendsNothing()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemory();
        ApplicationUser user = await Stored(dbContext);
        FakeEmailService email = new FakeEmailService(null);
        RecordingLogger<SendEmailWhenUserActivatedEvent> logger = new RecordingLogger<SendEmailWhenUserActivatedEvent>();

        dbContext.Remove(user);
        await ((DbContext)dbContext).SaveChangesAsync();

        await new SendEmailWhenUserActivatedEvent(dbContext, email, logger).Handle(new UserActivatedEvent(user), CancellationToken.None);

        email.Sent.Should().BeEmpty();
        RecordingLogger<SendEmailWhenUserActivatedEvent>.Entry entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain("user.not_found");
    }

    [Fact(DisplayName = "SendEmailConfirmationWhenUserCreatedEventHandler: missing email settings are logged as an error with their code")]
    public async Task Created_NotConfigured_LogsError()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemory();
        ApplicationUser user = await Stored(dbContext);
        FakeEmailService email = new FakeEmailService(new EmailErrors.NotConfigured());
        RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler> logger = new RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler>();

        await new SendEmailConfirmationWhenUserCreatedEventHandler(logger, dbContext, email).Handle(new UserCreatedEvent(user), CancellationToken.None);

        email.Sent.Should().Equal(user.Email);
        RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler>.Entry entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Contain("email.not_configured");
        entry.Exception.Should().BeNull();
    }

    [Fact(DisplayName = "SendEmailConfirmationWhenUserCreatedEventHandler: a sent email is logged as information, with no error")]
    public async Task Created_Sent_LogsInformation()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemory();
        ApplicationUser user = await Stored(dbContext);
        FakeEmailService email = new FakeEmailService(null);
        RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler> logger = new RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler>();

        await new SendEmailConfirmationWhenUserCreatedEventHandler(logger, dbContext, email).Handle(new UserCreatedEvent(user), CancellationToken.None);

        email.Sent.Should().Equal(user.Email);
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Information);
    }

    private static async Task<ApplicationUser> Stored(ApplicationDbContext dbContext)
    {
        ApplicationUser user = ApplicationUser.Create("Ada", "Lovelace", $"ada-{Guid.NewGuid():N}@example.com", "+254700000000", "hash");
        dbContext.Add(user);

        // The base method: nothing here needs the audit fields or domain events.
        await ((DbContext)dbContext).SaveChangesAsync();

        return user;
    }

    private sealed class FakeEmailService(SendEmailErrors? result) : IEmailService
    {
        public List<string> Sent { get; } = [];

        public Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
        {
            Sent.Add(toEmail);

            return Task.FromResult(result);
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public sealed record Entry(LogLevel Level, string Message, Exception? Exception);

        public List<Entry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(new Entry(logLevel, formatter(state, exception), exception));
    }
}
