using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The state endpoints, PUT with <c>{ "enabled": bool }</c> for everyone, an organization or a user, and the kill switch:
/// a feature that doesn't exist is <c>FeatureErrors.NotFound</c> (404, <c>feature.not_found</c>), and a gated endpoint
/// whose flag is off for the caller is answered by the feature gate with <c>FeatureErrors.Disabled</c> (403,
/// <c>feature.disabled</c>). Setting the state that already holds succeeds with the same answer, so each is safe to retry.
/// A change applies on the server that made it from its next request. The global state's cases, S1 to S11, are in
/// docs/issues/features-set-global-state.md.
/// </summary>
/// <remarks>
/// The gated endpoint is GET /todos (<see cref="FeatureAdmin.GatedKey"/>). The kill switch is only changed on a host with
/// a database of its own: it changes the feature for every user, and the other test classes share one database. So is the
/// global state of the gated feature; the other global-state tests switch a feature of their own, which gates nothing.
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
        await using WebApplicationFactory<Program> host = IsolatedHost("kill-switch");
        HttpClient client = host.CreateClient();
        FeatureAdmin admin = await FeatureAdmin.SignUp(client, host.Services);
        await admin.GrantSystemAdmin(host.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, FeatureAdmin.GatedKey);

        // Asked first, so the switch has to replace a snapshot the gate is already deciding from.
        (await client.GetAsync(Routes.Todos.Collection)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Switch(active: true)).GetProperty("active").GetBoolean().Should().BeTrue();
        HttpResponseMessage closed = await client.GetAsync(Routes.Todos.Collection);

        JsonElement again = await Switch(active: true);
        JsonElement reopened = await Switch(active: false);
        HttpResponseMessage open = await client.GetAsync(Routes.Todos.Collection);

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

    [Fact(DisplayName = "Control plane: with every kill switch on, signing in, refreshing and managing flags still work")]
    public async Task EveryKillSwitchOn_LeavesTheControlPlaneWorking()
    {
        await using WebApplicationFactory<Program> host = IsolatedHost("control-plane");
        HttpClient client = host.CreateClient();
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        await client.CreateSoloUser(credentials.Email, credentials.Password);
        // Signed in before the switches go on: whether a system admin is checked per request, not in the token.
        HttpClient adminClient = host.CreateClient();
        FeatureAdmin admin = await FeatureAdmin.SignUp(adminClient, host.Services);
        await admin.GrantSystemAdmin(host.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, FeatureAdmin.GatedKey);
        await SwitchEverythingOff(host.Services);

        LoginResponseDTO login = await client.LoginWithDetailsAsync(credentials.Email, credentials.Password);
        HttpResponseMessage refresh = await client.PostAsJsonAsync(Routes.Auth.Refresh, new { login.RefreshToken });
        client.SetBearerToken(login.AccessToken);
        HttpResponseMessage gated = await client.GetAsync(Routes.Todos.Collection);
        HttpResponseMessage myFeatures = await client.GetAsync(Routes.Features.CurrentUser);
        HttpResponseMessage logout = await client.PostAsync(Routes.Auth.Logout, null);

        HttpResponseMessage toggleOrganization = await adminClient.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = true });
        HttpResponseMessage toggleUser = await adminClient.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true });
        HttpResponseMessage killSwitchOff = await adminClient.PutAsJsonAsync(KillSwitch(featureId), new { Active = false });

        refresh.StatusCode.Should().Be(HttpStatusCode.OK, because: "token refresh is never gated");
        gated.StatusCode.Should().Be(HttpStatusCode.Forbidden, because: "a declared flag behind its kill switch is closed");
        myFeatures.StatusCode.Should().Be(HttpStatusCode.OK);
        logout.IsSuccessStatusCode.Should().BeTrue();
        toggleOrganization.StatusCode.Should().Be(HttpStatusCode.OK);
        toggleUser.StatusCode.Should().Be(HttpStatusCode.OK);
        killSwitchOff.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "FeatureKillSwitchCommand: a body without active is a 400 naming active")]
    public async Task KillSwitch_MissingActive_IsInvalid()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);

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
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);

        HttpResponseMessage response = await Client.PutAsJsonAsync(OrganizationState(featureId, other.OrganizationId), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("organization.not_found");
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: switching a feature off for an organization turns its endpoint into a 403 feature.disabled problem")]
    public async Task ToggleOrganization_Off_GatesTheFeature()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await Client.GetAsync(Routes.Todos.Collection)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage toggle = await Client.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = false });

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement state = await toggle.Content.ReadFromJsonAsync<JsonElement>();
        state.GetProperty("organizationId").GetString().Should().Be(admin.OrganizationId.ToString());
        state.GetProperty("enabled").GetBoolean().Should().BeFalse();
        state.TryGetProperty("userId", out _).Should().BeFalse(because: "null members are left out");
        (await OverridesOf(featureId, FeatureScope.Organization, admin)).Should().ContainSingle()
            .Which.Should().Match<FeatureOverride>(featureOverride => featureOverride.IsEnabled == false && featureOverride.UserId == null);

        HttpResponseMessage response = await Client.GetAsync(Routes.Todos.Collection);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "Feature not enabled");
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
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await Client.GetAsync(Routes.Todos.Collection)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage toggle = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = false });

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement state = await toggle.Content.ReadFromJsonAsync<JsonElement>();
        state.GetProperty("userId").GetString().Should().Be(admin.UserId.ToString());
        state.GetProperty("enabled").GetBoolean().Should().BeFalse();
        (await OverridesOf(featureId, FeatureScope.User, admin)).Should().ContainSingle().Which.IsEnabled.Should().BeFalse();

        HttpResponseMessage response = await Client.GetAsync(Routes.Todos.Collection);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "Feature not enabled");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: a user's state wins over their organization's")]
    public async Task ToggleUser_On_WinsOverTheOrganizationOff()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);

        (await Client.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage organizationOff = await Client.GetAsync(Routes.Todos.Collection);
        (await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage userOn = await Client.GetAsync(Routes.Todos.Collection);

        organizationOff.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        userOn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: a user's state leaves their organization's override alone")]
    public async Task ToggleUser_LeavesTheOrganizationOverride()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await Client.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = true })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Was a bug: the user toggle updated every override with the user's ID, the organization's included.
        (await OverridesOf(featureId, FeatureScope.Organization, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == true);
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: setting the state a user has returns 200 with it, and saves nothing new")]
    public async Task ToggleUser_SameState_ReturnsTheState()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);

        HttpResponseMessage first = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true });
        HttpResponseMessage again = await Client.PutAsJsonAsync(UserState(featureId, admin.UserId), new { Enabled = true });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enabled").GetBoolean().Should().BeTrue();
        (await OverridesOf(featureId, FeatureScope.User, admin)).Should().ContainSingle().Which.IsEnabled.Should().BeTrue();
    }

    [Fact(DisplayName = "S1 ToggleFeatureCommand: switching a feature off returns its settings with enabled false, and saves it")]
    public async Task Global_Off_ReturnsTheSettings_AndSavesThem()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        Feature before = await NewFeature(enabled: true);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(State(before.Id), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement feature = await response.Content.ReadFromJsonAsync<JsonElement>();
        feature.GetProperty("id").GetString().Should().Be(before.Id.ToString());
        feature.GetProperty("name").GetString().Should().Be(before.Name);
        feature.GetProperty("group").GetString().Should().Be(before.Group);
        feature.GetProperty("enabled").GetBoolean().Should().BeFalse();
        feature.GetProperty("killSwitch").GetBoolean().Should().BeFalse();
        feature.GetProperty("deprecated").GetBoolean().Should().BeFalse();
        feature.GetProperty("updatedAt").GetDateTime().Should().BeAfter(before.CreatedOn, because: "it changed");
        (await Saved(before.Id)).IsEnabled.Should().BeFalse();
    }

    [Fact(DisplayName = "S2 ToggleFeatureCommand: a feature switched off and on again reads back as on in the feature list")]
    public async Task Global_OffThenOn_ReadsBackOn()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        Feature feature = await NewFeature(enabled: true);

        HttpResponseMessage off = await admin.Client.PutAsJsonAsync(State(feature.Id), new { Enabled = false });
        HttpResponseMessage offListed = await admin.Client.GetAsync(Listed(feature));
        HttpResponseMessage on = await admin.Client.PutAsJsonAsync(State(feature.Id), new { Enabled = true });
        HttpResponseMessage onListed = await admin.Client.GetAsync(Listed(feature));

        off.StatusCode.Should().Be(HttpStatusCode.OK);
        on.StatusCode.Should().Be(HttpStatusCode.OK);
        (await on.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enabled").GetBoolean().Should().BeTrue();
        (await OnlyRow(offListed)).GetProperty("enabled").GetBoolean().Should().BeFalse();
        (await OnlyRow(onListed)).GetProperty("enabled").GetBoolean().Should().BeTrue();
    }

    [Theory(DisplayName = "S3 ToggleFeatureCommand: setting the state a feature already has returns 200 with it, and saves nothing")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Global_SameState_ReturnsTheState_AndSavesNothing(bool enabled)
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        Feature before = await NewFeature(enabled: enabled);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(State(before.Id), new { Enabled = enabled });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement feature = await response.Content.ReadFromJsonAsync<JsonElement>();
        feature.GetProperty("enabled").GetBoolean().Should().Be(enabled);
        Feature after = await Saved(before.Id);
        after.Version.Should().Be(before.Version, because: "a retry saves nothing, so it can't fail on a concurrent change");
        after.LastUpdatedOn.Should().BeNull();
    }

    [Fact(DisplayName = "S4 ToggleFeatureCommand: switching a feature leaves its kill switch and every override as they were")]
    public async Task Global_Switching_LeavesTheKillSwitchAndOverrides()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        await admin.GrantSystemAdmin(_factory.Services);
        Feature before = await NewFeature(enabled: true, killSwitch: true);
        await AddOverride(FeatureOverride.Create(before.Id, FeatureScope.Organization, organizationId: admin.OrganizationId, isEnabled: true));
        await AddOverride(FeatureOverride.Create(before.Id, FeatureScope.User, userId: admin.UserId, isEnabled: false));

        HttpResponseMessage response = await Client.PutAsJsonAsync(State(before.Id), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync());
        JsonElement feature = await response.Content.ReadFromJsonAsync<JsonElement>();
        feature.GetProperty("killSwitch").GetBoolean().Should().BeTrue();
        feature.GetProperty("organizationOverrides").GetInt32().Should().Be(1);
        feature.GetProperty("userOverrides").GetInt32().Should().Be(1);
        (await Saved(before.Id)).IsKillSwitch.Should().BeTrue();
        (await EveryOverrideOf(before.Id)).Should().BeEquivalentTo(
            [(FeatureScope.Organization, (bool?)true), (FeatureScope.User, (bool?)false)],
            because: "an override says what an organization or a user chose, whatever the global state");
    }

    [Fact(DisplayName = "S5 ToggleFeatureCommand: switched off, a feature's endpoint is closed to everyone without an override from the next request, and switched on it opens again")]
    public async Task Global_Off_ClosesTheEndpointFromTheNextRequest_AndOnOpensIt()
    {
        await using WebApplicationFactory<Program> host = IsolatedHost("global-state");
        HttpClient adminClient = host.CreateClient();
        FeatureAdmin admin = await FeatureAdmin.SignUp(adminClient, host.Services);
        await admin.GrantSystemAdmin(host.Services);
        HttpClient userClient = host.CreateClient();
        await FeatureAdmin.SignUp(userClient, host.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, FeatureAdmin.GatedKey);

        // Asked first, so the switch has to replace a snapshot the gate is already deciding from.
        (await userClient.GetAsync(Routes.Todos.Collection)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await adminClient.PutAsJsonAsync(State(featureId), new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage closed = await userClient.GetAsync(Routes.Todos.Collection);
        (await adminClient.PutAsJsonAsync(State(featureId), new { Enabled = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage open = await userClient.GetAsync(Routes.Todos.Collection);

        await FeatureAdmin.ShouldBeProblem(closed, HttpStatusCode.Forbidden, "feature.disabled", "Feature not enabled");
        open.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "S6 ToggleFeatureCommand: an organization that switched a feature on keeps it when it's switched off for everyone")]
    public async Task Global_Off_LeavesAnOrganizationThatSwitchedItOn()
    {
        await using WebApplicationFactory<Program> host = IsolatedHost("global-state-override");
        HttpClient adminClient = host.CreateClient();
        FeatureAdmin admin = await FeatureAdmin.SignUp(adminClient, host.Services);
        await admin.GrantSystemAdmin(host.Services);
        HttpClient chosenClient = host.CreateClient();
        FeatureAdmin chosen = await FeatureAdmin.SignUp(chosenClient, host.Services);
        HttpClient othersClient = host.CreateClient();
        await FeatureAdmin.SignUp(othersClient, host.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, FeatureAdmin.GatedKey);
        (await chosenClient.PutAsJsonAsync(OrganizationState(featureId, chosen.OrganizationId), new { Enabled = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        (await adminClient.PutAsJsonAsync(State(featureId), new { Enabled = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage chosenAnswer = await chosenClient.GetAsync(Routes.Todos.Collection);
        HttpResponseMessage othersAnswer = await othersClient.GetAsync(Routes.Todos.Collection);

        chosenAnswer.StatusCode.Should().Be(HttpStatusCode.OK, because: "the organization's own state wins over the global one");
        othersAnswer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact(DisplayName = "S7 ToggleFeatureCommand: a deprecated feature returns a 409 problem with feature.deprecated, and keeps its state")]
    public async Task Global_Deprecated_ReturnsConflictProblem_AndKeepsTheState()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        Feature before = await NewFeature(enabled: true, deprecated: true);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(State(before.Id), new { Enabled = false });

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Conflict, "feature.deprecated", "Feature deprecated");
        Feature after = await Saved(before.Id);
        after.IsEnabled.Should().BeTrue();
        after.Version.Should().Be(before.Version);
    }

    [Fact(DisplayName = "S8 ToggleFeatureCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task Global_UnknownFeature_ReturnsNotFoundProblem()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(State(FakeData.UnknownId), new { Enabled = false });

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "S9 ToggleFeatureCommand: an organization admin who isn't a system admin gets a 403 problem with request.forbidden, and nothing changes")]
    public async Task Global_OrganizationAdmin_ReturnsForbiddenProblem_AndChangesNothing()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);
        Feature before = await NewFeature(enabled: true);

        HttpResponseMessage response = await Client.PutAsJsonAsync(State(before.Id), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.forbidden");
        (await Saved(before.Id)).IsEnabled.Should().BeTrue();
    }

    [Fact(DisplayName = "S10 ToggleFeatureCommand: signed out, it returns 401 and nothing changes")]
    public async Task Global_SignedOut_ReturnsUnauthorized()
    {
        Feature before = await NewFeature(enabled: true);

        HttpResponseMessage response = await _factory.CreateClient().PutAsJsonAsync(State(before.Id), new { Enabled = false });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Saved(before.Id)).IsEnabled.Should().BeTrue();
    }

    [Fact(DisplayName = "S11 ToggleFeatureCommand: a body without enabled is a 400 naming enabled")]
    public async Task Global_MissingEnabled_IsInvalid()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        Feature feature = await NewFeature(enabled: true);

        HttpResponseMessage response = await admin.Client.PutAsJsonAsync(State(feature.Id), new { });

        HttpValidationProblemDetails problem = await response.ReadValidationProblemAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.Errors.Keys.Should().ContainSingle(key => key.EndsWith("enabled", StringComparison.Ordinal));
    }

    private WebApplicationFactory<Program> IsolatedHost(string name) =>
        _factory.WithOwnDatabase($"{name}-{Guid.NewGuid():N}");

    // Straight to the database, as an operator might, then reloaded the way a toggle reloads.
    private static async Task SwitchEverythingOff(IServiceProvider services)
    {
        using (IServiceScope scope = services.CreateScope())
        {
            IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            foreach (Feature feature in await dbContext.GetQueryable<Feature>().ToArrayAsync())
                feature.SetKillSwitch(true);

            (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
        }

        await services.GetRequiredService<IFeatureSnapshotLoader>().ReloadAsync(CancellationToken.None);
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

    // A feature no endpoint declares: switching it changes nothing for the other tests on the shared database.
    private async Task<Feature> NewFeature(bool enabled, bool killSwitch = false, bool deprecated = false)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Feature feature = Feature.Create(group: "Tests", name: $"Tests.{Guid.NewGuid():N}", isEnabled: enabled, isKillSwitch: killSwitch);

        if (deprecated)
            feature.MarkAsDeprecated();

        dbContext.Add(feature);
        (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();

        return await Saved(feature.Id);
    }

    private async Task AddOverride(FeatureOverride featureOverride)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        dbContext.Add(featureOverride);
        (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
    }

    private async Task<Feature> Saved(FeatureId featureId)
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()
            .GetQueryable<Feature>()
            .AsNoTracking()
            .SingleAsync(feature => feature.Id == featureId);
    }

    private async Task<(FeatureScope Scope, bool? Enabled)[]> EveryOverrideOf(FeatureId featureId)
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        FeatureOverride[] overrides = await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()
            .GetQueryable<FeatureOverride>()
            .AsNoTracking()
            .Where(featureOverride => featureOverride.FeatureId == featureId)
            .ToArrayAsync();

        return [.. overrides.Select(featureOverride => (featureOverride.Scope, featureOverride.IsEnabled))];
    }

    private static async Task<JsonElement> OnlyRow(HttpResponseMessage listed)
    {
        listed.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement page = await listed.Content.ReadFromJsonAsync<JsonElement>();

        return page.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
    }

    private static string Listed(Feature feature) =>
        $"{Routes.Features.Collection}?q={Uri.EscapeDataString(feature.Name)}";

    private static string State(string featureId) =>
        Routes.Features.State.Replace("{featureId}", featureId);

    private static string KillSwitch(string featureId) =>
        Routes.Features.KillSwitch.Replace("{featureId}", featureId);

    private static string OrganizationState(string featureId, string organizationId) =>
        Routes.Features.OrganizationState.Replace("{featureId}", featureId).Replace("{organizationId}", organizationId);

    private static string UserState(string featureId, string userId) =>
        Routes.Features.UserState.Replace("{featureId}", featureId).Replace("{userId}", userId);
}
