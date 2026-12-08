using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using Xunit.Abstractions;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class LoginWithEmailCommandTests(
    CustomWebApplicationFactory factory,
    ITestOutputHelper testOutputHelper
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "LoginWithEmailCommand: Valid credentials return auth response")]
    public async Task LoginWithEmail_ValidCredentials_ReturnsAuthResponse()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Create user first
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: userCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        LoginResponseDTO? authResponse = await response.Content
            .ReadFromJsonAsync<LoginResponseDTO>(options: JsonSerializerOptions.Web);

        testOutputHelper.WriteLine(
            $"Response: {JsonSerializer.Serialize(authResponse, JsonSerializerOptions.Web)}"
        );

        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        body.TryGetProperty("success", out _).Should().BeFalse(because: "a success body is the tokens themselves, with no envelope");
        body.TryGetProperty("data", out _).Should().BeFalse();

        // Validate LoginResponseDTO structure and content
        authResponse!.Should().NotBeNull();
        authResponse!.AccessToken.Should().NotBeNullOrWhiteSpace();
        authResponse!.RefreshToken.Should().NotBeNullOrWhiteSpace();
        authResponse!.AuthTokenExpiry.Should().BeAfter(DateTime.UtcNow);
        authResponse!.RefreshTokenExpiry.Should().BeAfter(DateTime.UtcNow);
        authResponse!.RefreshTokenExpiry.Should().BeAfter(authResponse!.AuthTokenExpiry);
        
        // Validate User information
        authResponse!.User.Should().NotBeNull();
        authResponse!.User.Email.Should().Be(userCredentials.Email);
        authResponse!.User.Id.Should().NotBeEmpty();
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an account that isn't active yet is a 401 auth.account_inactive, and only to its own password")]
    public async Task LoginWithEmail_InactiveAccount_IsRefused()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string userId, string email, string password) = await admin.AddPendingMemberAsync();

        HttpResponseMessage pending = await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = password });
        HttpResponseMessage guessed = await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = "Wr0ng-Passw0rd!" });

        await pending.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.account_inactive");
        await guessed.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        (await admin.Client.PostAsync(Routes.Users.Activate.Replace("{id}", userId), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = email, Password = password })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an unknown email returns a 401 problem, auth.invalid_credentials")]
    public async Task LoginWithEmail_InvalidCredentials_ReturnsUnauthorizedWithSpecificError()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO invalidCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = "nonexistent@example.com",
            Password = "WrongPassword123!"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: invalidCredentials
        );

        // Assert
        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        problem.GetProperty("title").GetString().Should().Be("Invalid email or password");
        problem.GetProperty("detail").GetString().Should().Be("No account matches this email and password. Check both and try again.");
        problem.TryGetProperty("data", out JsonElement _).Should().BeFalse();
    }

    [Fact(DisplayName = "LoginWithEmailCommand: a wrong password returns the same 401 problem as an unknown email")]
    public async Task LoginWithEmail_WrongPasswordForExistingUser_ReturnsUnauthorizedWithSpecificError()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        LoginWithEmailPasswordRequestDTO wrongPasswordCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = userCredentials.Email,
            Password = "WrongPassword123!"
        };

        LoginWithEmailPasswordRequestDTO unknownEmailCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = $"unknown-{Guid.NewGuid():N}@example.com",
            Password = "WrongPassword123!"
        };

        // Act
        HttpResponseMessage wrongPassword = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: wrongPasswordCredentials
        );

        HttpResponseMessage unknownEmail = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: unknownEmailCredentials
        );

        // Assert: nothing in the response says whether the account exists.
        JsonElement wrongPasswordProblem = await wrongPassword.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        JsonElement unknownEmailProblem = await unknownEmail.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        wrongPasswordProblem.GetProperty("title").GetString().Should().Be("Invalid email or password");
        unknownEmailProblem.GetProperty("title").GetString().Should().Be(wrongPasswordProblem.GetProperty("title").GetString());
        unknownEmailProblem.GetProperty("detail").GetString().Should().Be(wrongPasswordProblem.GetProperty("detail").GetString());
    }
    
    [Fact(DisplayName = "LoginWithEmailCommand: Empty credentials return bad request with validation errors")]
    public async Task LoginWithEmail_EmptyCredentials_ReturnsBadRequestWithValidationErrors()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO emptyCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = "",
            Password = ""
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: emptyCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().HaveCount(2);
        problem.Errors["email"].Should().Equal("Email must not be empty.");
        problem.Errors["password"].Should().Equal("Password must not be empty.");
        problem.Extensions.Should().NotContainKey("success", because: "problem details carry no envelope fields");
        problem.Extensions["code"]!.ToString().Should().Be("request.invalid");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Null email returns bad request with validation error")]
    public async Task LoginWithEmail_NullEmail_ReturnsBadRequestWithValidationError()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO credentialsWithNullEmail = new LoginWithEmailPasswordRequestDTO
        {
            Email = null!,
            Password = "ValidPassword123!"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: credentialsWithNullEmail
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A null is caught by the generated check for non-nullable members, before the DTO's own rules.
        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().ContainKey("email").WhoseValue.Should().Equal("Email is required.");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Empty password returns bad request with validation error")]
    public async Task LoginWithEmail_EmptyPassword_ReturnsBadRequestWithValidationError()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO credentialsWithEmptyPassword = new LoginWithEmailPasswordRequestDTO
        {
            Email = "valid@example.com",
            Password = ""
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: credentialsWithEmptyPassword
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors["password"].Should().Equal("Password must not be empty.");
        problem.Errors.Should().NotContainKey("email");
    }
    
    [Theory(DisplayName = "LoginWithEmailCommand: Invalid email formats return bad request with specific validation error")]
    [InlineData("invalid-email")]
    [InlineData("@example.com")]
    [InlineData("test@")]
    [InlineData("test.example.com")]
    [InlineData("test@.com")]
    [InlineData("test@example.")]
    [InlineData("two words@example.com")]
    public async Task LoginWithEmail_InvalidEmailFormats_ReturnsBadRequestWithSpecificValidationError(string invalidEmail)
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO invalidCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = invalidEmail,
            Password = "ValidPassword123!"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: invalidCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // The message never repeats the value: it may be someone's real address, typed into the wrong field.
        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors["email"].Should().Equal("Email must be a valid email address.");
        problem.Errors.Should().NotContainKey("password");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Multiple validation errors are returned together")]
    public async Task LoginWithEmail_MultipleValidationErrors_ReturnsAllValidationErrors()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO invalidCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = "invalid-email-format",
            Password = ""
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: invalidCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().HaveCount(2);
        problem.Errors["email"].Should().Equal("Email must be a valid email address.");
        problem.Errors["password"].Should().Equal("Password must not be empty.");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: whitespace around the email is ignored, as registration ignores it")]
    public async Task LoginWithEmail_ValidEmailWithWhitespace_SignsIn()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        LoginWithEmailPasswordRequestDTO credentialsWithWhitespace = new LoginWithEmailPasswordRequestDTO
        {
            Email = $"  {userCredentials.Email}  ",
            Password = userCredentials.Password
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: credentialsWithWhitespace
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an email of only whitespace is a 400 on email, checked after trimming")]
    public async Task LoginWithEmail_WhitespaceOnlyEmail_ReturnsBadRequest()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: new { Email = "   ", Password = "ValidPassword123!" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().ContainKey("email");
        problem.Errors.Should().NotContainKey("password");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an email registered with capitals signs in typed in lower case")]
    public async Task LoginWithEmail_MixedCaseRegistration_SignsInLowerCase()
    {
        string email = $"Ada.Lovelace.{Guid.NewGuid():N}@Example.COM";
        const string password = "Analytical-Engine-1843";
        await Client.CreateSoloUser(email, password);

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: new { Email = email.ToLowerInvariant(), Password = password });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an unknown email takes as long as a wrong password, so timing doesn't reveal accounts")]
    public async Task LoginWithEmail_UnknownEmail_TakesAsLongAsWrongPassword()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        object wrongPassword = new { userCredentials.Email, Password = "WrongPassword123!" };
        object unknownEmail = new { Email = $"unknown-{Guid.NewGuid():N}@example.com", Password = "WrongPassword123!" };

        // Warm up both paths, then interleave the samples so drift in machine load hits both alike.
        await TimedLogin(wrongPassword);
        await TimedLogin(unknownEmail);

        List<double> wrongPasswordTimes = [];
        List<double> unknownEmailTimes = [];

        for (int i = 0; i < 15; i++)
        {
            wrongPasswordTimes.Add(await TimedLogin(wrongPassword));
            unknownEmailTimes.Add(await TimedLogin(unknownEmail));
        }

        double wrongPasswordMedian = Median(wrongPasswordTimes);
        double unknownEmailMedian = Median(unknownEmailTimes);

        testOutputHelper.WriteLine($"Median wrong password: {wrongPasswordMedian:F1} ms, unknown email: {unknownEmailMedian:F1} ms");

        // Without the fix an unknown email answers in under 10% of the time; half to double leaves room for a busy machine.
        unknownEmailMedian.Should().BeInRange(wrongPasswordMedian * 0.5, wrongPasswordMedian * 2);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: a password hashed at a lower cost is rehashed at the configured cost on sign-in")]
    public async Task LoginWithEmail_LowerCostHash_IsRehashedOnSignIn()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        int configured = _factory.Services.GetRequiredService<IOptions<PasswordHashingSettings>>().Value.Iterations;
        PasswordHasher oldHasher = new(Options.Create(new PasswordHashingSettings { Iterations = configured / 2 }));

        await WithUser(userCredentials.Email, user => user.ChangePasswordHash(oldHasher.HashPassword(userCredentials.Password)));

        HttpResponseMessage first = await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        string? storedHash = null;
        await WithUser(userCredentials.Email, user => storedHash = user.PasswordHash);
        storedHash.Should().StartWith($"{configured}.", because: "the hash is replaced by one at the configured cost");

        HttpResponseMessage second = await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: after 5 failures in a row the next sign-in is a 429 auth.too_many_attempts with Retry-After, even with the right password")]
    public async Task LoginWithEmail_FiveFailures_LocksTheEmail()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        for (int i = 0; i < 5; i++)
            await (await Client.PostAsJsonAsync(Routes.Auth.Login, new { userCredentials.Email, Password = "WrongPassword123!" }))
                .ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        HttpResponseMessage locked = await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials);

        JsonElement problem = await locked.ShouldBeAuthProblemAsync(HttpStatusCode.TooManyRequests, "auth.too_many_attempts");
        problem.GetProperty("title").GetString().Should().Be("Too many sign-in attempts");
        problem.GetProperty("detail").GetString().Should().Be("Too many failed sign-ins for this email. Wait for the number of seconds in Retry-After, or reset your password.");
        problem.EnumerateObject().Select(member => member.Name).Should().NotContain(name => name.Contains("retry", StringComparison.OrdinalIgnoreCase),
            because: "the wait is sent as a header, not in the body");

        locked.Headers.RetryAfter.Should().NotBeNull();
        locked.Headers.RetryAfter!.Delta.Should().BeGreaterThan(TimeSpan.Zero).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(1));
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an email with no account locks exactly like one with an account")]
    public async Task LoginWithEmail_UnknownEmail_LocksTheSameWay()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        string unknownEmail = $"unknown-{Guid.NewGuid():N}@example.com";

        for (int i = 0; i < 5; i++)
        {
            await Client.PostAsJsonAsync(Routes.Auth.Login, new { userCredentials.Email, Password = "WrongPassword123!" });
            await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = unknownEmail, Password = "WrongPassword123!" });
        }

        HttpResponseMessage known = await Client.PostAsJsonAsync(Routes.Auth.Login, new { userCredentials.Email, Password = "WrongPassword123!" });
        HttpResponseMessage unknown = await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = unknownEmail, Password = "WrongPassword123!" });

        JsonElement knownProblem = await known.ShouldBeAuthProblemAsync(HttpStatusCode.TooManyRequests, "auth.too_many_attempts");
        JsonElement unknownProblem = await unknown.ShouldBeAuthProblemAsync(HttpStatusCode.TooManyRequests, "auth.too_many_attempts");

        unknownProblem.GetProperty("detail").GetString().Should().Be(knownProblem.GetProperty("detail").GetString());
        unknown.Headers.RetryAfter.Should().NotBeNull();
    }

    [Fact(DisplayName = "LoginWithEmailCommand: a successful sign-in resets the count of failures")]
    public async Task LoginWithEmail_Success_ResetsFailures()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        object wrong = new { userCredentials.Email, Password = "WrongPassword123!" };

        for (int i = 0; i < 4; i++)
            await Client.PostAsJsonAsync(Routes.Auth.Login, wrong);

        (await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials)).StatusCode.Should().Be(HttpStatusCode.OK);

        for (int i = 0; i < 4; i++)
            (await Client.PostAsJsonAsync(Routes.Auth.Login, wrong)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "LoginWithEmailCommand: failures count against the email as typed in any case or spacing")]
    public async Task LoginWithEmail_FailuresCountPerNormalizedEmail()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        string[] spellings = [userCredentials.Email.ToUpperInvariant(), $" {userCredentials.Email} ", userCredentials.Email.ToLowerInvariant()];

        for (int i = 0; i < 5; i++)
            await Client.PostAsJsonAsync(Routes.Auth.Login, new { Email = spellings[i % spellings.Length], Password = "WrongPassword123!" });

        (await Client.PostAsJsonAsync(Routes.Auth.Login, userCredentials)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private async Task<double> TimedLogin(object credentials)
    {
        // Clears the lockout this many failures would cause: the throttle answers without hashing, which isn't what's timed.
        using (IServiceScope scope = _factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ISignInThrottle>().ResetAsync(EmailOf(credentials), CancellationToken.None);

        long start = Stopwatch.GetTimestamp();
        HttpResponseMessage response = await Client.PostAsJsonAsync(Routes.Auth.Login, credentials);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        return elapsed;
    }

    private static string EmailOf(object credentials) =>
        ((string)credentials.GetType().GetProperty("Email")!.GetValue(credentials)!).Trim().ToLowerInvariant();

    private static double Median(List<double> samples) => samples.Order().ElementAt(samples.Count / 2);

    /// <summary>Loads the user with this exact email in a scope of its own, runs <paramref name="act"/>, and saves.</summary>
    private async Task WithUser(string email, Action<ApplicationUser> act)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        ApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        ApplicationUser user = await dbContext.Set<ApplicationUser>().IgnoreQueryFilters().SingleAsync(existing => existing.Email == email);
        act(user);

        // The base method: nothing here needs the audit fields or domain events.
        await ((DbContext)dbContext).SaveChangesAsync();
    }

    [Fact(DisplayName = "LoginWithEmailCommand: an email registered in lower case signs in typed in capitals")]
    public async Task LoginWithEmail_EmailCaseSensitivity_HandlesCorrectly()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await Client.CreateSoloUser(userCredentials.Email.ToLowerInvariant(), userCredentials.Password);

        LoginWithEmailPasswordRequestDTO upperCaseEmailCredentials = new LoginWithEmailPasswordRequestDTO
        {
            Email = userCredentials.Email.ToUpperInvariant(),
            Password = userCredentials.Password
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Auth.Login,
            value: upperCaseEmailCredentials
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
