using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.Organizations.Commands;

/// <summary>
/// DELETE /api/v1/organizations/{organizationId}/members/{memberId}: cases R1–R18 of docs/issues/organizations-remove-member.md.
/// Each test signs up its own admin, who gets a fresh organization: tests share one database.
/// </summary>
public class OrganizationMemberDeleteCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    // The route is the contract: these tests are written before the endpoint, so no Routes constant names it yet.
    private const string MemberPath = "/api/v1/organizations/{organizationId}/members/{memberId}";
    private const string MembersPath = "/api/v1/organizations/{organizationId}/members";

    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "R1 OrganizationMemberDeleteCommand: an admin removes an active member, who is gone from the list")]
    public async Task Admin_RemovesActiveMember()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string memberId = await MembershipIdAsync(admin, admin.OrganizationId, member.UserId);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, memberId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Equal(admin.UserId);
    }

    [Fact(DisplayName = "R2 OrganizationMemberDeleteCommand: an admin removes a pending member")]
    public async Task Admin_RemovesPendingMember()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        (string pendingUserId, _, _) = await admin.AddPendingMemberAsync();
        string memberId = await MembershipIdAsync(admin, admin.OrganizationId, pendingUserId);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, memberId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
        (await UserIdsAsync(admin.Client, $"{Members(admin.OrganizationId)}?status=Pending")).Should().BeEmpty();
    }

    [Fact(DisplayName = "R3 OrganizationMemberDeleteCommand: a removed member loses the organization and its todos at once, on the token they already had")]
    public async Task RemovedMember_LosesAccessAtOnce()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string todo = await CreateTodoAsync(admin);
        string organization = Routes.Organizations.Item.Replace("{id}", admin.OrganizationId);

        (await member.Client.GetAsync(todo)).StatusCode.Should().Be(HttpStatusCode.OK, because: "a member sees the organization's todos before removal");
        (await member.Client.GetAsync(organization)).StatusCode.Should().Be(HttpStatusCode.OK);

        await RemoveAsync(admin, admin.OrganizationId, member.UserId);

        (await member.Client.GetAsync(organization)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.Client.GetAsync(todo)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "R4 OrganizationMemberDeleteCommand: a removed member who signs in again gets no token for the organization")]
    public async Task RemovedMember_SignsInWithoutTheOrganization()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);

        await RemoveAsync(admin, admin.OrganizationId, member.UserId);

        string token = await _factory.CreateClient().LoginAsync(member.Email, member.Password);
        new JwtSecurityTokenHandler().ReadJwtToken(token).Claims
            .Where(claim => claim.Type == "organizationId")
            .Select(claim => claim.Value)
            .Should().NotContain(admin.OrganizationId);
    }

    [Fact(DisplayName = "R5 OrganizationMemberDeleteCommand: a removed member loses the permissions of the organization's roles")]
    public async Task RemovedMember_LosesTheOrganizationsRoles()
    {
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        string roleId = await CreateAsync(systemAdmin, Routes.Roles.Collection, new { Name = "Editor", Description = "Edits things", admin.OrganizationId });
        string permissionName = $"Edit{Guid.NewGuid():N}";
        await CreateAsync(systemAdmin, Routes.Permissions.Collection, new { Name = permissionName, Description = "Edits", RoleId = roleId, PermissionTypes = new[] { "RoleBased" } });

        (string memberUserId, string email, string password) = await admin.AddPendingMemberAsync(roleId);
        (await admin.Client.PostAsync(Routes.Users.Activate.Replace("{id}", memberUserId), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpClient member = _factory.CreateClient();
        member.SetBearerToken(await member.LoginAsync(email, password));
        string permissions = Routes.Users.Permissions.Replace("{userId}", memberUserId);

        (await member.GetStringAsync(permissions)).Should().Contain(permissionName, because: "the role gives it before removal");

        await RemoveAsync(admin, admin.OrganizationId, memberUserId);

        HttpResponseMessage response = await member.GetAsync(permissions);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        (await response.Content.ReadAsStringAsync()).Should().NotContain(permissionName);
    }

    [Fact(DisplayName = "R6 OrganizationMemberDeleteCommand: removing the same member again returns 404 organization.member_not_found")]
    public async Task RemovingTwice_IsNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string memberId = await MembershipIdAsync(admin, admin.OrganizationId, member.UserId);

        (await admin.Client.DeleteAsync(Member(admin.OrganizationId, memberId))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        HttpResponseMessage again = await admin.Client.DeleteAsync(Member(admin.OrganizationId, memberId));

        await ShouldBeProblem(again, HttpStatusCode.NotFound, "organization.member_not_found");
    }

    [Fact(DisplayName = "R7 OrganizationMemberDeleteCommand: an unknown member returns 404 organization.member_not_found")]
    public async Task UnknownMember_IsNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, FakeData.UnknownId));

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.member_not_found");
    }

    [Fact(DisplayName = "R8 OrganizationMemberDeleteCommand: another organization's member, under your own organization, returns 404 and stays")]
    public async Task OtherOrganizationsMember_IsNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount otherAdmin = await TestAccount.SignUpAsync(_factory);
        TestAccount otherMember = await otherAdmin.AddMemberAsync(_factory);
        string otherMemberId = await MembershipIdAsync(otherAdmin, otherAdmin.OrganizationId, otherMember.UserId);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, otherMemberId));

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.member_not_found");
        (await UserIdsAsync(otherAdmin.Client, Members(otherAdmin.OrganizationId))).Should().Contain(otherMember.UserId);
    }

    [Fact(DisplayName = "R9 OrganizationMemberDeleteCommand: a member who isn't an admin gets 403 and nobody is removed")]
    public async Task NonAdminMember_IsForbidden()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        TestAccount colleague = await admin.AddMemberAsync(_factory);
        string colleagueId = await MembershipIdAsync(admin, admin.OrganizationId, colleague.UserId);

        HttpResponseMessage response = await member.Client.DeleteAsync(Member(admin.OrganizationId, colleagueId));

        await ShouldBeProblem(response, HttpStatusCode.Forbidden, "request.forbidden");
        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Contain(colleague.UserId);
    }

    [Fact(DisplayName = "R10 OrganizationMemberDeleteCommand: a stranger gets 404 organization.not_found")]
    public async Task Stranger_GetsOrganizationNotFound()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string memberId = await MembershipIdAsync(admin, admin.OrganizationId, member.UserId);
        TestAccount stranger = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await stranger.Client.DeleteAsync(Member(admin.OrganizationId, memberId));

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "R11 OrganizationMemberDeleteCommand: a system admin removes a member of any organization")]
    public async Task SystemAdmin_RemovesAMember()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount member = await admin.AddMemberAsync(_factory);
        string memberId = await MembershipIdAsync(admin, admin.OrganizationId, member.UserId);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await systemAdmin.Client.DeleteAsync(Member(admin.OrganizationId, memberId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Equal(admin.UserId);
    }

    [Fact(DisplayName = "R12 OrganizationMemberDeleteCommand: the only admin can't remove themselves: 409 organization.last_admin")]
    public async Task OnlyAdmin_CantRemoveThemselves()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string adminMemberId = await MembershipIdAsync(admin, admin.OrganizationId, admin.UserId);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, adminMemberId));

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "organization.last_admin");
        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Equal(admin.UserId);
    }

    [Fact(DisplayName = "R13 OrganizationMemberDeleteCommand: a system admin can't remove an organization's only admin either")]
    public async Task SystemAdmin_CantRemoveTheOnlyAdmin()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string adminMemberId = await MembershipIdAsync(admin, admin.OrganizationId, admin.UserId);
        TestAccount systemAdmin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await systemAdmin.Client.DeleteAsync(Member(admin.OrganizationId, adminMemberId));

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "organization.last_admin");
    }

    [Fact(DisplayName = "R14 OrganizationMemberDeleteCommand: with two admins, one removes the other")]
    public async Task Admin_RemovesAnotherAdmin()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount secondAdmin = await admin.AddMemberAsync(_factory);
        await MakeAdminAsync(secondAdmin.UserId);
        string secondAdminId = await MembershipIdAsync(admin, admin.OrganizationId, secondAdmin.UserId);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, secondAdminId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
        (await UserIdsAsync(admin.Client, Members(admin.OrganizationId))).Should().Equal(admin.UserId);
    }

    [Fact(DisplayName = "R15 OrganizationMemberDeleteCommand: with two admins, one removes themselves and loses the organization")]
    public async Task Admin_RemovesThemselves_WhenAnotherAdminRemains()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        TestAccount secondAdmin = await admin.AddMemberAsync(_factory);
        await MakeAdminAsync(secondAdmin.UserId);
        string secondAdminId = await MembershipIdAsync(admin, admin.OrganizationId, secondAdmin.UserId);

        HttpResponseMessage response = await secondAdmin.Client.DeleteAsync(Member(admin.OrganizationId, secondAdminId));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
        await ShouldBeProblem(await secondAdmin.Client.GetAsync(Members(admin.OrganizationId)), HttpStatusCode.NotFound, "organization.not_found");
    }

    [Fact(DisplayName = "R16 OrganizationMemberDeleteCommand: a memberId that isn't an ID returns 400 request.malformed")]
    public async Task MalformedMemberId_IsMalformed()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);

        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(admin.OrganizationId, "not-an-id"));

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "request.malformed");
    }

    [Fact(DisplayName = "R17 OrganizationMemberDeleteCommand: an unauthenticated request returns 401")]
    public async Task Unauthenticated_Gets401()
    {
        TestAccount admin = await TestAccount.SignUpAsync(_factory);
        string adminMemberId = await MembershipIdAsync(admin, admin.OrganizationId, admin.UserId);

        HttpResponseMessage response = await _factory.CreateClient().DeleteAsync(Member(admin.OrganizationId, adminMemberId));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "R18 OrganizationMemberDeleteCommand: the OpenAPI document lists the operation and its error codes")]
    public void OpenApiDocument_ListsTheOperation()
    {
        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        document.Paths.Keys.Should().Contain(MemberPath);
        document.Paths[MemberPath].Operations!.Keys.Should().Contain(HttpMethod.Delete);
        OpenApiOperation operation = document.Paths[MemberPath].Operations![HttpMethod.Delete];

        operation.OperationId.Should().Be("OrganizationMemberDeleteCommand");

        string[] CodesOf(string status) =>
            operation.Responses![status].Content!["application/problem+json"].Schema!.Properties!["code"].Enum!
                .Select(code => code!.GetValue<string>()).ToArray();

        CodesOf("403").Should().Contain("request.forbidden");
        CodesOf("404").Should().BeEquivalentTo("organization.not_found", "organization.member_not_found");
        CodesOf("409").Should().Contain("organization.last_admin");
    }

    private static string Members(string organizationId) => MembersPath.Replace("{organizationId}", organizationId);

    private static string Member(string organizationId, string memberId) =>
        MemberPath.Replace("{organizationId}", organizationId).Replace("{memberId}", memberId);

    /// <summary>The membership ID of <paramref name="userId"/>, as the member list shows it to <paramref name="caller"/>.</summary>
    private static async Task<string> MembershipIdAsync(TestAccount caller, string organizationId, string userId)
    {
        HttpResponseMessage response = await caller.Client.GetAsync($"{Members(organizationId)}?limit=100");
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        Page<OrganizationMemberViewModel> page = await response.Content.ReadPageAsync<OrganizationMemberViewModel>();

        return page.Data.Single(member => member.UserId == userId).Id;
    }

    /// <summary>Removes <paramref name="userId"/>'s membership as <paramref name="admin"/>, and asserts it worked.</summary>
    private static async Task RemoveAsync(TestAccount admin, string organizationId, string userId)
    {
        string memberId = await MembershipIdAsync(admin, organizationId, userId);
        HttpResponseMessage response = await admin.Client.DeleteAsync(Member(organizationId, memberId));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, because: await response.Content.ReadAsStringAsync());
    }

    private static async Task<string[]> UserIdsAsync(HttpClient client, string url)
    {
        HttpResponseMessage response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        Page<OrganizationMemberViewModel> page = await response.Content.ReadPageAsync<OrganizationMemberViewModel>();
        return page.Data.Select(member => member.UserId).ToArray();
    }

    /// <summary>Creates a todo in <paramref name="admin"/>'s organization and returns its URL.</summary>
    private static async Task<string> CreateTodoAsync(TestAccount admin)
    {
        HttpResponseMessage created = await admin.Client.PostAsJsonAsync(Routes.Todos.Collection, new TodoCreateDTO { Title = "Before removal" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, because: await created.Content.ReadAsStringAsync());
        string id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        return Routes.Todos.Item.Replace("{id}", id);
    }

    private static async Task<string> CreateAsync(TestAccount systemAdmin, string route, object body)
    {
        HttpResponseMessage response = await systemAdmin.Client.PostAsJsonAsync(route, body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, because: await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    /// <summary>Makes the user an admin of their only organization in the database: no endpoint does it.</summary>
    private async Task MakeAdminAsync(string userId)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ApplicationUserId id = userId;

        OrganizationUser membership = await dbContext.GetQueryable<OrganizationUser>().SingleAsync(member => member.UserId == id);
        membership.IsAdmin = true;

        (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
    }

    private static async Task<JsonElement> ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status, because: await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().Should().Be(code);
        return problem;
    }
}
