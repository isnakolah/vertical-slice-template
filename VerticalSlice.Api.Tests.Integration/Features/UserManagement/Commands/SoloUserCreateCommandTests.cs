using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class SoloUserCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "SoloUserCreateCommand: Valid user creation returns access token")]
    public async Task CreateSoloUser_ValidRequest_ReturnsAccessToken()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Act
        var token = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert
        token.Should().NotBeNullOrWhiteSpace();
    }
    
    [Fact(DisplayName = "SoloUserCreateCommand: Duplicate email returns a conflict naming the email")]
    public async Task CreateSoloUser_DuplicateEmail_ReturnsConflict()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create user first time
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        // Act - try to create same user again
        var createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = userCredentials.Email,
            Password = userCredentials.Password,
            PhoneNumber = FakeData.UniquePhoneNumber
        };
        
        var response = await Client.PostCreateUser(createUserRequest);
        
        // Assert: the request was well formed; it clashes with data that exists, so it's a 409, not a 400.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("email").WhoseValue.Should().Equal("Email is already in use.");
        problem.Errors.Should().NotContainKey("phoneNumber");
    }
    
    [Theory(DisplayName = "SoloUserCreateCommand: Invalid email formats return bad request")]
    [InlineData("invalid-email")]
    [InlineData("@example.com")]
    [InlineData("test@")]
    [InlineData("test.example.com")]
    [InlineData("")]
    public async Task CreateSoloUser_InvalidEmailFormats_ReturnsBadRequest(string invalidEmail)
    {
        // Arrange
        var createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = invalidEmail,
            Password = "ValidPassword123!",
            PhoneNumber = "+1234567890"
        };
        
        // Act
        var response = await Client.PostCreateUser(createUserRequest);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    
    [Theory(DisplayName = "SoloUserCreateCommand: Invalid passwords return bad request")]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("password")]
    [InlineData("PASSWORD")]
    [InlineData("Password")]
    public async Task CreateSoloUser_InvalidPasswords_ReturnsBadRequest(string invalidPassword)
    {
        // Arrange
        var createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = "test@example.com",
            Password = invalidPassword,
            PhoneNumber = "+1234567890"
        };
        
        // Act
        var response = await Client.PostCreateUser(createUserRequest);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
