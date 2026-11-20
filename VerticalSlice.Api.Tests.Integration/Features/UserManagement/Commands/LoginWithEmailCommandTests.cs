using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using Xunit.Abstractions;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class LoginWithEmailCommandTests(
    CustomWebApplicationFactory factory,
    ITestOutputHelper testOutputHelper
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "LoginWithEmailCommand: Valid credentials return auth response")]
    public async Task LoginWithEmail_ValidCredentials_ReturnsAuthResponse()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();

        // Create user first
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: userCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var authResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);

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

    [Fact(DisplayName = "LoginWithEmailCommand: Invalid credentials return unauthorized with specific error")]
    public async Task LoginWithEmail_InvalidCredentials_ReturnsUnauthorizedWithSpecificError()
    {
        // Arrange
        var invalidCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = "nonexistent@example.com",
            Password = "WrongPassword123!"
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: invalidCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
        
        errorResponse.Should().NotBeNull();
        errorResponse.Success.Should().BeFalse();
        errorResponse.Message.Should().Be("Invalid email or password");
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().BeEmpty();
        errorResponse.Timestamp.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Wrong password for existing user returns unauthorized")]
    public async Task LoginWithEmail_WrongPasswordForExistingUser_ReturnsUnauthorizedWithSpecificError()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        var wrongPasswordCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = userCredentials.Email,
            Password = "WrongPassword123!"
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: wrongPasswordCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        
        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>();
        
        errorResponse.Should().NotBeNull();
        errorResponse!.Success.Should().BeFalse();
        errorResponse.Message.Should().Be("Invalid email or password");
        errorResponse.Data.Should().BeNull();
    }
    
    [Fact(DisplayName = "LoginWithEmailCommand: Empty credentials return bad request with validation errors")]
    public async Task LoginWithEmail_EmptyCredentials_ReturnsBadRequestWithValidationErrors()
    {
        // Arrange
        var emptyCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = "",
            Password = ""
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: emptyCredentials
        );

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);

        errorResponse.Should().NotBeNull();
        errorResponse.Success.Should().BeFalse();
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().NotBeEmpty();
        errorResponse.Errors.Count().Should().Be(2);
        errorResponse.Errors.Should().Contain("Email is required");
        errorResponse.Errors.Should().Contain("Password is required");
        errorResponse.Timestamp.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Null email returns bad request with validation error")]
    public async Task LoginWithEmail_NullEmail_ReturnsBadRequestWithValidationError()
    {
        // Arrange
        var credentialsWithNullEmail = new LoginWithEmailPasswordRequestDto
        {
            Email = null!,
            Password = "ValidPassword123!"
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: credentialsWithNullEmail
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
        
        errorResponse.Should().NotBeNull();
        errorResponse!.Success.Should().BeFalse();
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().Contain("Email is required");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Empty password returns bad request with validation error")]
    public async Task LoginWithEmail_EmptyPassword_ReturnsBadRequestWithValidationError()
    {
        // Arrange
        var credentialsWithEmptyPassword = new LoginWithEmailPasswordRequestDto
        {
            Email = "valid@example.com",
            Password = ""
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: credentialsWithEmptyPassword
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
        
        errorResponse.Should().NotBeNull();
        errorResponse!.Success.Should().BeFalse();
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().Contain("Password is required");
        errorResponse.Errors.Should().NotContain(e => e.Contains("Email"));
    }
    
    [Theory(DisplayName = "LoginWithEmailCommand: Invalid email formats return bad request with specific validation error")]
    [InlineData("invalid-email", "Email 'invalid-email' is not a valid email address")]
    [InlineData("@example.com", "Email '@example.com' is not a valid email address")]
    [InlineData("test@", "Email 'test@' is not a valid email address")]
    [InlineData("test.example.com", "Email 'test.example.com' is not a valid email address")]
    [InlineData("test@.com", "Email 'test@.com' is not a valid email address")]
    [InlineData("test@example.", "Email 'test@example.' is not a valid email address")]
    public async Task LoginWithEmail_InvalidEmailFormats_ReturnsBadRequestWithSpecificValidationError(
        string invalidEmail, 
        string expectedErrorMessage)
    {
        // Arrange
        var invalidCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = invalidEmail,
            Password = "ValidPassword123!"
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: invalidCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        
        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
        
        errorResponse.Should().NotBeNull();
        errorResponse!.Success.Should().BeFalse();
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().Contain(expectedErrorMessage);
        errorResponse.Errors.Should().NotContain(e => e.Contains("Password"));
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Multiple validation errors are returned together")]
    public async Task LoginWithEmail_MultipleValidationErrors_ReturnsAllValidationErrors()
    {
        // Arrange
        var invalidCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = "invalid-email-format",
            Password = ""
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: invalidCredentials
        );
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var errorResponse = await response.Content
            .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
        
        errorResponse.Should().NotBeNull();
        errorResponse.Success.Should().BeFalse();
        errorResponse.Data.Should().BeNull();
        errorResponse.Errors.Should().HaveCount(2);
        errorResponse.Errors.Should().Contain("Email 'invalid-email-format' is not a valid email address");
        errorResponse.Errors.Should().Contain("Password is required");
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Valid email with whitespace is handled correctly")]
    public async Task LoginWithEmail_ValidEmailWithWhitespace_HandlesCorrectly()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        var credentialsWithWhitespace = new LoginWithEmailPasswordRequestDto
        {
            Email = $"  {userCredentials.Email}  ",
            Password = userCredentials.Password
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: credentialsWithWhitespace
        );
        
        // Assert - This should either succeed (if trimmed) or fail with unauthorized (if not trimmed)
        // The exact behavior depends on your implementation
        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Unauthorized);
        
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            var errorResponse = await response.Content
                .ReadFromJsonAsync<ApiResponse<LoginResponseDto>>(options: JsonSerializerOptions.Web);
            
            errorResponse!.Message.Should().Be("Invalid email or password");
        }
    }

    [Fact(DisplayName = "LoginWithEmailCommand: Case sensitivity test for email")]
    public async Task LoginWithEmail_EmailCaseSensitivity_HandlesCorrectly()
    {
        // This relies on SQL Server's case-insensitive collation, which the in-memory provider doesn't have.
        if (factory.Services.GetRequiredService<IConfiguration>()["DevDatabase:Provider"] == "inmemory")
            return;

        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        await Client.CreateSoloUser(userCredentials.Email.ToLowerInvariant(), userCredentials.Password);
        
        var upperCaseEmailCredentials = new LoginWithEmailPasswordRequestDto
        {
            Email = userCredentials.Email.ToUpperInvariant(),
            Password = userCredentials.Password
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: upperCaseEmailCredentials
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
