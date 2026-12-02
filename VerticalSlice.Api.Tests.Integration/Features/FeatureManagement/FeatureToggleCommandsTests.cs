using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The three state endpoints, PUT with <c>{ "enabled": bool }</c>: a feature that doesn't exist is
/// <c>FeatureErrors.NotFound</c> (404, <c>feature.not_found</c>), and a feature switched off for the caller is answered
/// by the feature gate with <c>FeatureErrors.Disabled</c> (403, <c>feature.disabled</c>). Setting the state that
/// already holds succeeds with the same answer, so each is safe to retry.
/// </summary>
/// <remarks>
/// The kill switch is only set to the state it's in: changing it changes the feature for every user, and the test
/// classes share one database.
/// </remarks>
public class FeatureToggleCommandsTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "FeatureKillSwitchCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task KillSwitch_UnknownFeature_ReturnsNotFoundProblem()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(KillSwitch(FakeData.UnknownId), new { Active = true });

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "FeatureKillSwitchCommand: it closes the feature to everyone from the next request, and opens it again")]
    public async Task KillSwitch_AppliesFromTheNextRequest_AndCanBeSwitchedBack()
    {
        // A database of its own: the other tests share one, and would lose the feature too.
        await using WebApplicationFactory<Program> host = _factory.WithWebHostBuilder(
            builder => builder.UseSetting("DevDatabase:Name", $"kill-switch-{Guid.NewGuid():N}"));
        HttpClient client = host.CreateClient();
        FeatureAdmin admin = await FeatureAdmin.SignUp(client, host.Services);
        await GrantSystemAdmin(host.Services, admin);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, "Features.FeatureManagement.GetCurrentOrganizationFeatures");

        // Asked first, so the gate already holds an answer that the switch has to replace.
        (await client.GetAsync(Routes.Features.CurrentOrganization)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Switch(active: true)).GetProperty("active").GetBoolean().Should().BeTrue();
        HttpResponseMessage closed = await client.GetAsync(Routes.Features.CurrentOrganization);

        JsonElement again = await Switch(active: true);
        JsonElement reopened = await Switch(active: false);
        HttpResponseMessage open = await client.GetAsync(Routes.Features.CurrentOrganization);

        closed.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await closed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("feature.disabled");
        again.GetProperty("active").GetBoolean().Should().BeTrue(because: "setting the state it has succeeds");
        reopened.GetProperty("featureId").GetString().Should().Be(featureId.ToString());
        reopened.GetProperty("active").GetBoolean().Should().BeFalse();
        reopened.GetProperty("updatedAt").ValueKind.Should().Be(JsonValueKind.String);
        open.StatusCode.Should().Be(HttpStatusCode.OK);

        async Task<JsonElement> Switch(bool active)
        {
            HttpResponseMessage response = await client.PutAsJsonAsync(KillSwitch(featureId), new { Active = active });
            response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());

            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
    }

    [Fact(DisplayName = "FeatureKillSwitchCommand: a body without active is a 400 naming active")]
    public async Task KillSwitch_MissingActive_IsInvalid()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetUserFeatures");

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(KillSwitch(featureId), new { });

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Errors.Keys.Should().ContainSingle(key => key.EndsWith("active", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task ToggleOrganization_UnknownFeature_ReturnsNotFoundProblem()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.PutAsJsonAsync(OrganizationState(FakeData.UnknownId, admin.OrganizationId), new { Enabled = false });

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: an organization you aren't a member of returns 404 organization.not_found")]
    public async Task ToggleOrganization_OtherOrganization_ReturnsNotFoundProblem()
    {
        FeatureAdmin other = await FeatureAdmin.SignUp(_factory.CreateClient(), _factory.Services);
        await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetOrganizationFeatures");

        HttpResponseMessage response = await Client.PutAsJsonAsync(OrganizationState(featureId, other.OrganizationId), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("organization.not_found");
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: switching a feature off for an organization turns its endpoint into a 403 feature.disabled problem")]
    public async Task ToggleOrganization_Off_GatesTheFeature()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetOrganizationFeatures");

        HttpResponseMessage toggle = await Client.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = false });

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement state = await toggle.Content.ReadFromJsonAsync<JsonElement>();
        state.GetProperty("organizationId").GetString().Should().Be(admin.OrganizationId.ToString());
        state.GetProperty("enabled").GetBoolean().Should().BeFalse();
        state.TryGetProperty("userId", out _).Should().BeFalse(because: "null members are left out");
        (await OverridesOf(featureId, FeatureScope.Organization, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == false);

        // The gate caches what it decides, so this is the first time this user asks for the feature.
        HttpResponseMessage response = await Client.GetAsync(Routes.Features.Organization.Replace("{organizationId}", admin.OrganizationId));

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "This feature isn't enabled for you or your organization.");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task ToggleUser_UnknownFeature_ReturnsNotFoundProblem()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.PutAsJsonAsync(UserState(FakeData.UnknownId, admin.UserId), new { Enabled = false });

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: switching a feature off for a user turns its endpoint into a 403 feature.disabled problem")]
    public async Task ToggleUser_Off_GatesTheFeature()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetCurrentOrganizationFeatures");

        HttpResponseMessage toggle = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = false });

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement state = await toggle.Content.ReadFromJsonAsync<JsonElement>();
        state.GetProperty("userId").GetString().Should().Be(admin.UserId.ToString());
        state.GetProperty("enabled").GetBoolean().Should().BeFalse();
        (await OverridesOf(featureId, FeatureScope.User, admin)).Should().ContainSingle().Which.IsEnabled.Should().BeFalse();

        // The gate caches what it decides, so this is the first time this user asks for the feature.
        HttpResponseMessage response = await Client.GetAsync(Routes.Features.CurrentOrganization);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "This feature isn't enabled for you or your organization.");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: a user's state leaves their organization's override alone")]
    public async Task ToggleUser_LeavesTheOrganizationOverride()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetOrganizationFeatures");

        (await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Was a bug: the user toggle updated every override with the user's ID, the organization's included.
        (await OverridesOf(featureId, FeatureScope.Organization, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == true);
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: setting the state a user has returns 200 with it, and saves nothing new")]
    public async Task ToggleUser_SameState_ReturnsTheState()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetUserFeatures");

        HttpResponseMessage first = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true });
        HttpResponseMessage again = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enabled").GetBoolean().Should().BeTrue();
        (await OverridesOf(featureId, FeatureScope.User, admin)).Should().ContainSingle().Which.IsEnabled.Should().BeTrue();
    }

    private static async Task GrantSystemAdmin(IServiceProvider services, FeatureAdmin admin)
    {
        using IServiceScope scope = services.CreateScope();
        string email = await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()
            .GetQueryable<ApplicationUser>()
            .Where(user => user.Id == admin.UserId)
            .Select(user => user.Email)
            .SingleAsync();

        (await SystemAdminCommand.RunAsync(["grant-system-admin", email], services)).Should().Be(0);
    }

    private async Task<FeatureOverride[]> OverridesOf(FeatureId featureId, FeatureScope scope, FeatureAdmin admin)
    {
        using IServiceScope serviceScope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = serviceScope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        FeatureOverride[] overrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsNoTracking()
            .Where(featureOverride => featureOverride.FeatureId == featureId && featureOverride.Scope == scope)
            .Where(featureOverride => scope == FeatureScope.User
                ? featureOverride.UserId == admin.UserId
                : featureOverride.OrganizationId == admin.OrganizationId)
            .ToArrayAsync();

        overrides.Should().NotBeEmpty();

        return overrides;
    }

    private static string KillSwitch(string featureId) =>
        Routes.Features.KillSwitch.Replace("{featureId}", featureId);

    private static string OrganizationState(string featureId, string organizationId) =>
        Routes.Features.OrganizationState.Replace("{featureId}", featureId).Replace("{organizationId}", organizationId);

    private static string UserState(string featureId, string userId) =>
        Routes.Features.UserState.Replace("{featureId}", featureId).Replace("{userId}", userId);
}
