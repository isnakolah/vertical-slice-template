using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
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
            requestUri: Routes.Users.LoginWithEmail,
            value: userCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        ApiResponse<LoginResponseDTO>? authResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDTO>>(options: JsonSerializerOptions.Web);

        testOutputHelper.WriteLine(
            $"Response: {JsonSerializer.Serialize(authResponse, JsonSerializerOptions.Web)}"
        );

        authResponse.Should().NotBeNull();
        authResponse.Success.Should().BeTrue();
        authResponse.Message.Should().NotBeNullOrWhiteSpace();
        authResponse.Errors.Should().BeEmpty();
        authResponse.Timestamp.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        // Validate LoginResponseDTO structure and content
        authResponse.Data.Should().NotBeNull();
        authResponse.Data.AccessToken.Should().NotBeNullOrWhiteSpace();
        authResponse.Data.RefreshToken.Should().NotBeNullOrWhiteSpace();
        authResponse.Data.AuthTokenExpiry.Should().BeAfter(DateTime.UtcNow);
        authResponse.Data.RefreshTokenExpiry.Should().BeAfter(DateTime.UtcNow);
        authResponse.Data.RefreshTokenExpiry.Should().BeAfter(authResponse.Data.AuthTokenExpiry);
        
        // Validate User information
        authResponse.Data.User.Should().NotBeNull();
        authResponse.Data.User.Email.Should().Be(userCredentials.Email);
        authResponse.Data.User.Id.Should().NotBeEmpty();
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
            requestUri: Routes.Users.LoginWithEmail,
            value: invalidCredentials
        );

        // Assert
        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        problem.GetProperty("message").GetString().Should().Be("Invalid email or password");
        problem.GetProperty("detail").GetString().Should().Be("Invalid email or password");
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
            requestUri: Routes.Users.LoginWithEmail,
            value: wrongPasswordCredentials
        );

        HttpResponseMessage unknownEmail = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: unknownEmailCredentials
        );

        // Assert: nothing in the response says whether the account exists.
        JsonElement wrongPasswordProblem = await wrongPassword.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        JsonElement unknownEmailProblem = await unknownEmail.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

        wrongPasswordProblem.GetProperty("message").GetString().Should().Be("Invalid email or password");
        unknownEmailProblem.GetProperty("message").GetString().Should().Be(wrongPasswordProblem.GetProperty("message").GetString());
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
            requestUri: Routes.Users.LoginWithEmail,
            value: emptyCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().HaveCount(2);
        problem.Errors["email"].Should().Equal("Email must not be empty.");
        problem.Errors["password"].Should().Equal("Password must not be empty.");
        problem.Extensions["success"]!.ToString().Should().Be("False");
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
            requestUri: Routes.Users.LoginWithEmail,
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
            requestUri: Routes.Users.LoginWithEmail,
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
            requestUri: Routes.Users.LoginWithEmail,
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
            requestUri: Routes.Users.LoginWithEmail,
            value: invalidCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();

        problem.Errors.Should().HaveCount(2);
        problem.Errors["email"].Should().Equal("Email must be a valid email address.");
        problem.Errors["password"].Should().Equal("Password must not be empty.");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Valid email with whitespace is handled correctly")]
    public async Task LoginWithEmail_ValidEmailWithWhitespace_HandlesCorrectly()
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
            requestUri: Routes.Users.LoginWithEmail,
            value: credentialsWithWhitespace
        );
        
        // Assert - This should either succeed (if trimmed) or fail with unauthorized (if not trimmed)
        // The exact behavior depends on your implementation
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Unauthorized);
        
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Unauthorized, "auth.invalid_credentials");

            problem.GetProperty("message").GetString().Should().Be("Invalid email or password");
        }
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Case sensitivity test for email")]
    public async Task LoginWithEmail_EmailCaseSensitivity_HandlesCorrectly()
    {
        // This relies on SQL Server's case-insensitive collation, which the in-memory provider doesn't have.
        if (_factory.Services.GetRequiredService<IConfiguration>()["DevDatabase:Provider"] == "inmemory")
            return;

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
            requestUri: Routes.Users.LoginWithEmail,
            value: upperCaseEmailCredentials
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
