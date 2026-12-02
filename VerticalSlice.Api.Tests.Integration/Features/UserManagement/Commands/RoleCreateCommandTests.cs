using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Tests.Integration.Features.Auth;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.UserManagement.Commands;

public class RoleCreateCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    [Fact(DisplayName = "RoleCreateCommand: a system admin creates a role in their organization, 201")]
    public async Task RoleCreate_ValidRequest_Succeeds()
    {
        await SignInAsSystemAdmin();

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Roles.Collection,
            new { Name = "TestRole", Description = "Test role for testing purposes" }
        );

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact(DisplayName = "RoleCreateCommand: a name the organization already has, in any case, returns a 409 problem naming the name")]
    public async Task RoleCreate_DuplicateName_ReturnsConflict()
    {
        await SignInAsSystemAdmin();

        (await Client.PostAsJsonAsync(Routes.Roles.Collection, new { Name = "DuplicateRole", Description = "First role" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Roles.Collection,
            new { Name = "duplicaterole", Description = "Second role with same name" }
        );

        JsonElement problem = await response.ShouldBeAuthProblemAsync(HttpStatusCode.Conflict, "auth.role_name_taken");
        problem.GetProperty("errors").GetProperty("name")[0].GetString().Should().Be("Your organization already has a role with this name.");
    }

    [Fact(DisplayName = "RoleCreateCommand: Invalid data returns bad request")]
    public async Task RoleCreate_InvalidData_ReturnsBadRequest()
    {
        // Arrange
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        string token = await CreateSystemAdmin(userCredentials.Email, userCredentials.Password);
        
        Client.DefaultRequestHeaders.Authorization = 
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        
        var invalidRoleRequest = new
        {
            Name = "", // Invalid - empty name
            Description = ""
        };

        // Act
        HttpResponseMessage response = await Client.PostAsJsonAsync(
            Routes.Roles.Collection,
            invalidRoleRequest
        );
        
        // Assert
        await response.ShouldBeAuthProblemAsync(HttpStatusCode.BadRequest, "request.invalid");
    }

    // The role goes to the organization in the token, so signing in again puts the new organization there.
    private async Task SignInAsSystemAdmin()
    {
        LoginWithEmailPasswordRequestDTO userCredentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await CreateSystemAdmin(userCredentials.Email, userCredentials.Password));
        await Client.CreateOrganization();
        Client.SetBearerToken(await Client.LoginAsync(userCredentials.Email, userCredentials.Password));
    }
}
