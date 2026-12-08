using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.TestHost;
using VerticalSlice.Api.Features.Auth.DTOs;
// The app's global alias for what IEmailService.SendAsync returns; global aliases don't cross assemblies.
using SendEmailErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.EmailErrors.SubjectMissing,
    VerticalSlice.Api.EmailErrors.NotConfigured,
    VerticalSlice.Api.EmailErrors.SendFailed>;

namespace VerticalSlice.Api.Tests.Integration.Features.Auth;

/// <summary>
/// Confirming an email address and resetting a password, end to end: the token is read out of the email the way a user
/// would follow the link. Emails are sent in the background, so each test waits for the one it expects.
/// </summary>
public class AccountEmailFlowTests(AccountEmailFlowTests.Factory factory) : IClassFixture<AccountEmailFlowTests.Factory>
{
    private const string ConfirmSubject = "Confirm your email";
    private const string ResetSubject = "Reset your password";

    private readonly HttpClient _client = factory.CreateClient();
    private readonly RecordingEmailService _emails = factory.Emails;

    // C6: confirming the address

    [Fact(DisplayName = "Email confirmation: a new account gets a link, and following it confirms the address")]
    public async Task Register_ThenConfirm_MarksEmailVerified()
    {
        (string email, string password) = await RegisterAsync();

        (await LoginAsync(email, password)).User.EmailVerified.Should().BeFalse();

        string token = await TokenFromEmailAsync(email, ConfirmSubject);
        HttpResponseMessage confirm = await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = token });

        confirm.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LoginAsync(email, password)).User.EmailVerified.Should().BeTrue();
    }

    [Fact(DisplayName = "Email confirmation: a token that isn't one the server sent is a 400 auth.email_token_invalid on token")]
    public async Task Confirm_UnknownToken_IsRejected()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = "not-a-token-we-sent" });

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.email_token_invalid");
        problem.GetProperty("errors").TryGetProperty("token", out _).Should().BeTrue();
    }

    [Fact(DisplayName = "Email confirmation: a token works once")]
    public async Task Confirm_SameTokenTwice_SecondIsRejected()
    {
        (string email, _) = await RegisterAsync();
        string token = await TokenFromEmailAsync(email, ConfirmSubject);

        (await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = token })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        await (await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = token }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.email_token_invalid");
    }

    [Fact(DisplayName = "Email confirmation: a resend replaces the earlier link, and only the new one works")]
    public async Task Resend_ReplacesEarlierToken()
    {
        (string email, _) = await RegisterAsync();
        string first = await TokenFromEmailAsync(email, ConfirmSubject);

        (await _client.PostAsJsonAsync(Routes.Auth.ResendEmail, new { Email = email })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        string second = await TokenFromEmailAsync(email, ConfirmSubject, count: 2);

        await (await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = first }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.email_token_invalid");
        (await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = second })).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact(DisplayName = "Email confirmation: a resend for an address with no account is the same 204, and sends nothing")]
    public async Task Resend_UnknownEmail_SameAnswerNoEmail()
    {
        string unknown = $"unknown-{Guid.NewGuid():N}@example.com";

        HttpResponseMessage response = await _client.PostAsJsonAsync(Routes.Auth.ResendEmail, new { Email = unknown });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        await _emails.ShouldStayEmptyAsync(unknown);
    }

    [Fact(DisplayName = "Email confirmation: a password reset token is refused for confirmation")]
    public async Task Confirm_WithResetToken_IsRejected()
    {
        (string email, _) = await RegisterAsync();
        (await _client.PostAsJsonAsync(Routes.Auth.ForgotPassword, new { Email = email })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        string resetToken = await TokenFromEmailAsync(email, ResetSubject);

        await (await _client.PostAsJsonAsync(Routes.Auth.ConfirmEmail, new { Token = resetToken }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.email_token_invalid");
    }

    // C7: resetting the password

    [Fact(DisplayName = "Password reset: forgot-password answers the same 204 for an unknown address, and emails only a known one")]
    public async Task Forgot_SameAnswerForKnownAndUnknown()
    {
        (string email, _) = await RegisterAsync();
        string unknown = $"unknown-{Guid.NewGuid():N}@example.com";

        HttpResponseMessage known = await _client.PostAsJsonAsync(Routes.Auth.ForgotPassword, new { Email = email });
        HttpResponseMessage missing = await _client.PostAsJsonAsync(Routes.Auth.ForgotPassword, new { Email = unknown });

        known.StatusCode.Should().Be(HttpStatusCode.NoContent);
        missing.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await missing.Content.ReadAsStringAsync()).Should().Be(await known.Content.ReadAsStringAsync());

        await TokenFromEmailAsync(email, ResetSubject);
        await _emails.ShouldStayEmptyAsync(unknown);
    }

    [Fact(DisplayName = "Password reset: the new password works, the old one doesn't, every session ends and the address is confirmed")]
    public async Task Reset_ChangesPasswordAndEndsSessions()
    {
        (string email, string oldPassword) = await RegisterAsync();
        LoginResponseDTO before = await LoginAsync(email, oldPassword);
        const string newPassword = "Brand-New-Passw0rd!";

        string token = await RequestResetTokenAsync(email);
        HttpResponseMessage reset = await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = newPassword });

        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = oldPassword })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await _client.PostAsJsonAsync(Routes.Auth.Refresh, new { RefreshToken = before.RefreshToken })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        LoginResponseDTO after = await LoginAsync(email, newPassword);
        after.User.EmailVerified.Should().BeTrue(because: "following the reset link proves the inbox is theirs");
    }

    [Fact(DisplayName = "Password reset: a token works once")]
    public async Task Reset_SameTokenTwice_SecondIsRejected()
    {
        (string email, _) = await RegisterAsync();
        string token = await RequestResetTokenAsync(email);

        (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = "First-New-Passw0rd!" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        JsonElement problem = await (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = "Second-New-Passw0rd!" }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.reset_token_invalid");
        problem.GetProperty("errors").TryGetProperty("token", out _).Should().BeTrue();
    }

    [Fact(DisplayName = "Password reset: a new forgot-password email replaces the earlier link")]
    public async Task Forgot_Twice_OnlyNewestTokenWorks()
    {
        (string email, _) = await RegisterAsync();
        string first = await RequestResetTokenAsync(email);
        (await _client.PostAsJsonAsync(Routes.Auth.ForgotPassword, new { Email = email })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        string second = await TokenFromEmailAsync(email, ResetSubject, count: 2);

        await (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = first, NewPassword = "Brand-New-Passw0rd!" }))
            .ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "auth.reset_token_invalid");
        (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = second, NewPassword = "Brand-New-Passw0rd!" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact(DisplayName = "Password reset: it lifts a sign-in lockout, so the new password signs in at once")]
    public async Task Reset_LiftsLockout()
    {
        (string email, _) = await RegisterAsync();

        for (int i = 0; i < 5; i++)
            await _client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = "WrongPassword123!" });

        (await _client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = "WrongPassword123!" }))
            .StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        string token = await RequestResetTokenAsync(email);
        (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = "Brand-New-Passw0rd!" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await _client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = "Brand-New-Passw0rd!" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "Password reset: a new password that breaks the registration rules is a 400 naming newPassword, and the token still works")]
    public async Task Reset_WeakPassword_IsRejectedAndTokenKept()
    {
        (string email, _) = await RegisterAsync();
        string token = await RequestResetTokenAsync(email);

        HttpResponseMessage weak = await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = "short" });

        weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        HttpValidationProblemDetails problem = await weak.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("newPassword");
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");

        (await _client.PostAsJsonAsync(Routes.Auth.ResetPassword, new { Token = token, NewPassword = "Brand-New-Passw0rd!" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    private async Task<(string Email, string Password)> RegisterAsync()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await _client.CreateSoloUser(credentials.Email, credentials.Password);

        return (credentials.Email, credentials.Password);
    }

    private async Task<LoginResponseDTO> LoginAsync(string email, string password)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = password });
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());

        return (await response.Content.ReadResourceAsync<LoginResponseDTO>())!;
    }

    private async Task<string> RequestResetTokenAsync(string email)
    {
        (await _client.PostAsJsonAsync(Routes.Auth.ForgotPassword, new { Email = email })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        return await TokenFromEmailAsync(email, ResetSubject);
    }

    /// <summary>The token in the link of the <paramref name="count"/>th email with this subject to the address.</summary>
    private async Task<string> TokenFromEmailAsync(string email, string subject, int count = 1)
    {
        RecordingEmailService.Sent sent = await _emails.WaitForAsync(email, subject, count);
        Match link = Regex.Match(sent.Body, "token=([A-Za-z0-9_-]+)");

        link.Success.Should().BeTrue(because: "the email carries a link with the token");
        return link.Groups[1].Value;
    }

    /// <summary>The app, with links configured and every email recorded instead of sent.</summary>
    public sealed class Factory : CustomWebApplicationFactory
    {
        public RecordingEmailService Emails { get; } = new RecordingEmailService();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder
                .UseSetting("AccountEmailSettings:ConfirmEmailLink", "https://app.test/confirm-email?token={token}")
                .UseSetting("AccountEmailSettings:ResetPasswordLink", "https://app.test/reset-password?token={token}")
                .ConfigureTestServices(services => services.AddSingleton<IEmailService>(Emails));
        }
    }

    public sealed class RecordingEmailService : IEmailService
    {
        public sealed record Sent(string To, string Subject, string Body);

        private readonly ConcurrentQueue<Sent> _sent = new ConcurrentQueue<Sent>();

        public Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
        {
            _sent.Enqueue(new Sent(toEmail, subject, htmlMessage));

            return Task.FromResult<SendEmailErrors?>(null);
        }

        public async Task<Sent> WaitForAsync(string to, string subject, int count)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);

            while (DateTime.UtcNow < deadline)
            {
                Sent[] matching = Matching(to, subject);

                if (matching.Length >= count)
                    return matching[count - 1];

                await Task.Delay(25);
            }

            throw new TimeoutException($"Email {count} with subject '{subject}' never arrived.");
        }

        /// <summary>Gives a background handler time to send, then checks it didn't.</summary>
        public async Task ShouldStayEmptyAsync(string to)
        {
            await Task.Delay(500);

            _sent.Where(sent => string.Equals(sent.To, to, StringComparison.OrdinalIgnoreCase)).Should().BeEmpty();
        }

        private Sent[] Matching(string to, string subject) => _sent
            .Where(sent => string.Equals(sent.To, to, StringComparison.OrdinalIgnoreCase) && sent.Subject == subject)
            .ToArray();
    }
}
