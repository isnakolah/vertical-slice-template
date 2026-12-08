using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.UserManagement;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Events;
// The app's global alias for what IEmailService.SendAsync returns; global aliases don't cross assemblies.
using SendEmailErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.EmailErrors.SubjectMissing,
    VerticalSlice.Api.EmailErrors.NotConfigured,
    VerticalSlice.Api.EmailErrors.SendFailed>;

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
        await using ApplicationDbContext dbContext = TestDbContexts.InMemorySavable(new FixedClock());
        ApplicationUser user = await Stored(dbContext);
        FakeEmailService email = new FakeEmailService(new EmailErrors.NotConfigured());
        RecordingLogger<AccountEmailSender> logger = new RecordingLogger<AccountEmailSender>();

        await CreatedHandler(dbContext, email, logger).Handle(new UserCreatedEvent(user), CancellationToken.None);

        email.Sent.Should().Equal(user.Email);
        RecordingLogger<AccountEmailSender>.Entry entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Contain("email.not_configured");
        entry.Exception.Should().BeNull();
    }

    [Fact(DisplayName = "SendEmailConfirmationWhenUserCreatedEventHandler: the email carries a stored confirmation token, and is logged as information")]
    public async Task Created_Sent_CarriesStoredToken()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemorySavable(new FixedClock());
        ApplicationUser user = await Stored(dbContext);
        FakeEmailService email = new FakeEmailService(null);
        RecordingLogger<AccountEmailSender> logger = new RecordingLogger<AccountEmailSender>();

        await CreatedHandler(dbContext, email, logger).Handle(new UserCreatedEvent(user), CancellationToken.None);

        email.Sent.Should().Equal(user.Email);
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Information);

        string token = System.Text.RegularExpressions.Regex.Match(email.Bodies.Single(), "token=([A-Za-z0-9_-]+)").Groups[1].Value;
        string hash = RefreshTokenService.ComputeSha256Hash(token);
        (await dbContext.GetQueryable<ApplicationUserEmailToken>().CountAsync(stored =>
            stored.TokenHash == hash && stored.UserId == user.Id && stored.Purpose == EmailTokenPurpose.EmailConfirmation))
            .Should().Be(1, because: "the link's token is stored, as a hash, for this user and purpose");
    }

    [Fact(DisplayName = "SendEmailConfirmationWhenUserCreatedEventHandler: a user whose address a provider vouched for gets no email")]
    public async Task Created_AlreadyVerified_SendsNothing()
    {
        await using ApplicationDbContext dbContext = TestDbContexts.InMemorySavable(new FixedClock());
        ApplicationUser user = ApplicationUser.CreateFromProvider("Ada", "Lovelace", $"ada-{Guid.NewGuid():N}@example.com", "Google");
        dbContext.Add(user);
        await ((DbContext)dbContext).SaveChangesAsync();
        FakeEmailService email = new FakeEmailService(null);

        await CreatedHandler(dbContext, email, new RecordingLogger<AccountEmailSender>()).Handle(new UserCreatedEvent(user), CancellationToken.None);

        email.Sent.Should().BeEmpty();
    }

    private static SendEmailConfirmationWhenUserCreatedEventHandler CreatedHandler(
        ApplicationDbContext dbContext, FakeEmailService email, RecordingLogger<AccountEmailSender> logger)
    {
        IOptions<AccountEmailSettings> settings = Options.Create(new AccountEmailSettings { ConfirmEmailLink = "https://app.example.com/confirm?token={token}" });
        AccountEmailSender sender = new AccountEmailSender(
            new EmailTokenService(dbContext, new FixedClock(), settings), dbContext, email, settings, logger);

        return new SendEmailConfirmationWhenUserCreatedEventHandler(
            new RecordingLogger<SendEmailConfirmationWhenUserCreatedEventHandler>(), dbContext, sender);
    }

    private sealed class FixedClock : IDateTimeService
    {
        public DateTime UtcNow { get; } = DateTime.UtcNow;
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
        public List<string> Bodies { get; } = [];

        public Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
        {
            Sent.Add(toEmail);
            Bodies.Add(htmlMessage);

            return Task.FromResult(result);
        }
    }
}
