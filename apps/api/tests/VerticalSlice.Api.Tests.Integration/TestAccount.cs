using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>Someone signed in on a client of their own, so one test can act as several people at once.</summary>
internal sealed record TestAccount(HttpClient Client, string UserId, string OrganizationId, string Email, string Password)
{
    /// <summary>Registers a new user, who is the admin of their own organization and a stranger to everyone else.</summary>
    public static async Task<TestAccount> SignUpAsync(CustomWebApplicationFactory factory)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        HttpClient client = factory.CreateClient();

        await client.CreateSoloUser(credentials.Email, credentials.Password);

        return await SignInAsync(client, credentials.Email, credentials.Password);
    }

    /// <summary>
    /// Registers a new user and makes them a system admin in the database, as the <c>grant-system-admin</c> command does:
    /// there's no endpoint for it.
    /// </summary>
    public static async Task<TestAccount> SignUpSystemAdminAsync(CustomWebApplicationFactory factory)
    {
        TestAccount account = await SignUpAsync(factory);

        (await SystemAdminCommand.RunAsync(["grant-system-admin", account.Email], factory.Services)).Should().Be(0);

        return account;
    }

    /// <summary>Adds a member to this admin's organization, activates them and signs them in.</summary>
    public async Task<TestAccount> AddMemberAsync(CustomWebApplicationFactory factory)
    {
        (string userId, string email, string password) = await AddPendingMemberAsync();

        HttpResponseMessage activated = await Client.PostAsync(Routes.Users.Activate.Replace("{id}", userId), null);
        activated.StatusCode.Should().Be(HttpStatusCode.OK, because: await activated.Content.ReadAsStringAsync());

        return await SignInAsync(factory.CreateClient(), email, password);
    }

    /// <summary>Adds a member to this admin's organization, who can't do anything until they're activated.</summary>
    public async Task<(string UserId, string Email, string Password)> AddPendingMemberAsync(string? roleId = null)
    {
        UserCreateRequestDTO newUser = FakeData.FakeUserCreateRequestDTO.Generate();
        HttpResponseMessage added = await Client.PostAsJsonAsync(Routes.Organizations.Members.Replace("{organizationId}", OrganizationId), MemberRequest(newUser, roleId));
        added.StatusCode.Should().Be(HttpStatusCode.Created, because: await added.Content.ReadAsStringAsync());

        JsonElement member = await added.Content.ReadFromJsonAsync<JsonElement>();

        return (member.GetProperty("userId").GetString()!, newUser.Email.Value, newUser.Password.Value);
    }

    /// <summary>A valid body for <see cref="Routes.Organizations.Members"/>.</summary>
    public static object MemberRequest(UserCreateRequestDTO newUser, string? roleId = null) => new
    {
        OrganizationEmail = $"member-{Guid.NewGuid():N}@example.com",
        OrganizationPhone = FakeData.UniquePhoneNumber,
        RoleId = roleId,
        NewUser = new
        {
            newUser.FirstName,
            newUser.LastName,
            Email = newUser.Email.Value,
            Password = newUser.Password.Value,
            PhoneNumber = FakeData.UniquePhoneNumber,
        },
    };

    private static async Task<TestAccount> SignInAsync(HttpClient client, string email, string password)
    {
        string token = await client.LoginAsync(email, password);
        client.SetBearerToken(token);

        JsonElement me = await client.GetFromJsonAsync<JsonElement>(Routes.Users.Current);

        // The token names the organization it's for; no endpoint returns it on its own.
        string organizationId = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token).Claims
            .Single(claim => claim.Type == "organizationId").Value;

        return new TestAccount(client, me.GetProperty("id").GetString()!, organizationId, email, password);
    }
}
