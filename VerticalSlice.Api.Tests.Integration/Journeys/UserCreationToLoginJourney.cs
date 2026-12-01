using System.Net;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Journeys;

public class UserCreationToLoginJourney(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "Complete user journey: Create user and login successfully")]
    public async Task CompleteUserJourney_ShouldSucceed_WhenValidCredentials()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Act 1: Create user
        string createToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert 1: User creation should return a valid token
        createToken.Should().NotBeNullOrWhiteSpace();

        // Act 2: Login with same credentials
        string loginToken = await Client.LoginAsync(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert 2: Login should return a valid token
        loginToken.Should().NotBeNullOrWhiteSpace();
        
        // Assert 3: Both tokens should be valid JWT format (basic validation)
        createToken.Should().Contain(".");
        loginToken.Should().Contain(".");
    }
    
    [Fact(DisplayName = "User journey: Login fails with incorrect password after successful creation")]
    public async Task UserJourney_LoginShouldFail_WhenIncorrectPassword()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string wrongPassword = "WrongPassword123!";

        // Act 1: Create user successfully
        string createToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert 1: User creation succeeded
        createToken.Should().NotBeNullOrWhiteSpace();

        // Act 2: Attempt login with wrong password
        LoginWithEmailPasswordRequestDTO loginRequest = new LoginWithEmailPasswordRequestDTO
        {
            Email = userCredentials.Email,
            Password = wrongPassword
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: loginRequest
        );
        
        // Assert 2: Login should fail
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "User journey: Login fails with non-existent email")]
    public async Task UserJourney_LoginShouldFail_WhenEmailDoesNotExist()
    {
        // Arrange
        string nonExistentEmail = "nonexistent@example.com";
        string password = "Password123!";

        // Act: Attempt login with non-existent email
        LoginWithEmailPasswordRequestDTO loginRequest = new LoginWithEmailPasswordRequestDTO
        {
            Email = nonExistentEmail,
            Password = password
        };

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: loginRequest
        );
        
        // Assert: Login should fail
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
    
    [Fact(DisplayName = "User journey: Multiple users can be created and login independently")]
    public async Task UserJourney_MultipleUsers_ShouldLoginIndependently()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO user1Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        LoginWithEmailPasswordRequestDTO user2Credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();

        // Act 1: Create first user
        string user1CreateToken = await Client.CreateSoloUser(
            email: user1Credentials.Email,
            password: user1Credentials.Password
        );

        // Act 2: Create second user
        string user2CreateToken = await Client.CreateSoloUser(
            email: user2Credentials.Email,
            password: user2Credentials.Password
        );
        
        // Assert: Both users created successfully
        user1CreateToken.Should().NotBeNullOrWhiteSpace();
        user2CreateToken.Should().NotBeNullOrWhiteSpace();

        // Act 3: Both users login with their own credentials
        string user1LoginToken = await Client.LoginAsync(
            email: user1Credentials.Email,
            password: user1Credentials.Password
        );

        string user2LoginToken = await Client.LoginAsync(
            email: user2Credentials.Email,
            password: user2Credentials.Password
        );
        
        // Assert: Both users can login successfully
        user1LoginToken.Should().NotBeNullOrWhiteSpace();
        user2LoginToken.Should().NotBeNullOrWhiteSpace();

        // Assert: All tokens are different (each user gets unique tokens)
        string[] tokens = new[] { user1CreateToken, user2CreateToken, user1LoginToken, user2LoginToken };
        tokens.Should().OnlyHaveUniqueItems();
    }
    
    [Fact(DisplayName = "User journey: User cannot create duplicate account with same email")]
    public async Task UserJourney_DuplicateEmail_ShouldFail()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        UserCreateRequestDTO fakeUserData = FakeData.FakeUserCreateRequestDTO.Generate();

        // Act 1: Create first user successfully
        string firstToken = await Client.CreateSoloUser(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert 1: First user creation succeeded
        firstToken.Should().NotBeNullOrWhiteSpace();

        // Act 2: Attempt to create another user with same email
        UserCreateRequestDTO duplicateUserDTO = new UserCreateRequestDTO
        {
            FirstName = fakeUserData.FirstName,
            LastName = fakeUserData.LastName,
            Email = userCredentials.Email, // Same email as first user
            Password = "DifferentPassword123!",
            PhoneNumber = fakeUserData.PhoneNumber
        };

        HttpResponseMessage response = await Client.PostCreateUser(duplicateUserDTO);
        
        // Assert 2: Duplicate user creation conflicts with the existing account
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Act 3: Original user should still be able to login
        string loginToken = await Client.LoginAsync(
            email: userCredentials.Email,
            password: userCredentials.Password
        );
        
        // Assert 3: Original user login still works
        loginToken.Should().NotBeNullOrWhiteSpace();
    }
    
    [Theory(DisplayName = "User journey: Login fails with invalid email formats")]
    [InlineData("invalid-email")]
    [InlineData("@example.com")]
    [InlineData("test@")]
    [InlineData("")]
    public async Task UserJourney_LoginShouldFail_WhenInvalidEmailFormat(string invalidEmail)
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO loginRequest = new LoginWithEmailPasswordRequestDTO
        {
            Email = invalidEmail,
            Password = "Password123!"
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            requestUri: Routes.Users.LoginWithEmail,
            value: loginRequest
        );
        
        // Assert: Should fail with bad request or unauthorized
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized);
    }
}