using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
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
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Act
        string token = await Client.CreateSoloUser(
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
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        
        // Create user first time
        await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);

        // Act - try to create same user again
        UserCreateRequestDTO createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = userCredentials.Email,
            Password = userCredentials.Password,
            PhoneNumber = FakeData.UniquePhoneNumber
        };

        HttpResponseMessage response = await Client.PostCreateUser(createUserRequest);
        
        // Assert: the request was well formed; it clashes with data that exists, so it's a 409, not a 400.
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("email").WhoseValue.Should().Equal("Email is already in use.");
        problem.Errors.Should().NotContainKey("phoneNumber");
        problem.Detail.Should().Be("The request conflicts with existing data.");
        problem.Extensions["code"].Should().BeOfType<JsonElement>().Which.GetString().Should().Be("user.details_taken");
        problem.Extensions.Should().NotContainKey("success", because: "problem details carry no envelope fields");
    }

    [Fact(DisplayName = "SoloUserCreateCommand: Duplicate email and phone number returns one conflict naming both")]
    public async Task CreateSoloUser_DuplicateEmailAndPhone_ReturnsConflictNamingBoth()
    {
        // Arrange
        UserCreateRequestDTO first = FakeData.FakeUserCreateRequestDTO.Generate();
        (await Client.PostCreateUser(first)).StatusCode.Should().Be(HttpStatusCode.Created);

        UserCreateRequestDTO second = FakeData.FakeUserCreateRequestDTO.Generate() with
        {
            Email = first.Email,
            PhoneNumber = first.PhoneNumber,
        };

        // Act
        HttpResponseMessage response = await Client.PostCreateUser(second);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("email").WhoseValue.Should().Equal("Email is already in use.");
        problem.Errors.Should().ContainKey("phoneNumber").WhoseValue.Should().Equal("Phone number is already in use.");
        problem.Extensions["code"].Should().BeOfType<JsonElement>().Which.GetString().Should().Be("user.details_taken");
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
        UserCreateRequestDTO createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = invalidEmail,
            Password = "ValidPassword123!",
            PhoneNumber = "+1234567890"
        };

        // Act
        HttpResponseMessage response = await Client.PostCreateUser(createUserRequest);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        problem.Errors.Should().ContainKey("email");
        problem.Extensions["code"].Should().BeOfType<JsonElement>().Which.GetString().Should().Be("request.invalid");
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
        UserCreateRequestDTO createUserRequest = new UserCreateRequestDTO
        {
            FirstName = "Test",
            LastName = "User",
            Email = "test@example.com",
            Password = invalidPassword,
            PhoneNumber = "+1234567890"
        };

        // Act
        HttpResponseMessage response = await Client.PostCreateUser(createUserRequest);
        
        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
