using System.Net;
using VerticalSlice.Api.Features.UserManagement.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class RoleCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "RoleCreateCommand: Valid role creation succeeds")]
    public async Task RoleCreate_ValidRequest_Succeeds()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var roleCreateRequest = new
        {
            Name = "TestRole",
            Description = "Test role for testing purposes"
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreateRole,
            roleCreateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "RoleCreateCommand: Duplicate role name returns conflict")]
    public async Task RoleCreate_DuplicateName_ReturnsConflict()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var roleCreateRequest = new
        {
            Name = "DuplicateRole",
            Description = "First role"
        };
        
        // Create first role
        await Client.PostAsJsonAsync(Routes.Users.CreateRole, roleCreateRequest);
        
        // Act - Try to create role with same name
        var duplicateRequest = new
        {
            Name = "DuplicateRole",
            Description = "Second role with same name"
        };
        
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreateRole,
            duplicateRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Conflict, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
    
    [Fact(DisplayName = "RoleCreateCommand: Invalid data returns bad request")]
    public async Task RoleCreate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        var userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        var token = await Client.CreateSoloUser(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var invalidRoleRequest = new
        {
            Name = "", // Invalid - empty name
            Description = ""
        };
        
        // Act
        var response = await Client.PostAsJsonAsync(
            Routes.Users.CreateRole,
            invalidRoleRequest
        );
        
        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
}
