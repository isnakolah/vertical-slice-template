using System.Net;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The three toggles: a feature that doesn't exist is <c>FeatureErrors.NotFound</c> (404, <c>feature.not_found</c>),
/// and a feature switched off for the caller is answered by the feature gate with <c>FeatureErrors.Disabled</c>
/// (403, <c>feature.disabled</c>).
/// </summary>
/// <remarks>
/// The kill switch's success path isn't exercised: it changes the feature for every user, and the test classes
/// share one database.
/// </remarks>
public class FeatureToggleCommandsTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "FeatureKillSwitchCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task KillSwitch_UnknownFeature_ReturnsNotFoundProblem()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.PutAsync(KillSwitch(FakeData.UnknownId, targetState: false), null);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "FeatureKillSwitchCommand: switching a feature to the state it's in returns 200 and changes nothing")]
    public async Task KillSwitch_SameState_ReturnsNoChange()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetUserFeatures");

        HttpResponseMessage response = await Client.PutAsync(KillSwitch(featureId, targetState: true), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<string>()).Should().Be("No change: feature already enabled.");
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task ToggleOrganization_UnknownFeature_ReturnsNotFoundProblem()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.PutAsync(ToggleOrganization(FakeData.UnknownId, admin.OrganizationId, targetState: false), null);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "ToggleOrganizationFeatureCommand: switching a feature off for an organization turns its endpoint into a 403 feature.disabled problem")]
    public async Task ToggleOrganization_Off_GatesTheFeature()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetOrganizationFeatures");

        HttpResponseMessage toggle = await Client.PutAsync(ToggleOrganization(featureId, admin.OrganizationId, targetState: false), null);

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        (await toggle.Content.ReadFromJsonAsync<string>()).Should().Be("Feature has been disabled for organization");
        (await OverridesOf(featureId, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == false);

        // The gate caches what it decides, so this is the first time this user asks for the feature.
        HttpResponseMessage response = await Client.GetAsync(Routes.Features.GetOrganization.Replace("{organizationId}", admin.OrganizationId));

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "This feature isn't enabled for you or your organization.");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: an unknown feature returns a 404 problem with feature.not_found")]
    public async Task ToggleUser_UnknownFeature_ReturnsNotFoundProblem()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.PutAsync(ToggleUser(FakeData.UnknownId, admin.UserId, targetState: false), null);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "feature.not_found", "Feature not found");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: switching a feature off for a user turns its endpoint into a 403 feature.disabled problem")]
    public async Task ToggleUser_Off_GatesTheFeature()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetCurrentOrganizationFeatures");

        HttpResponseMessage toggle = await Client.PutAsync(ToggleUser(featureId, admin.UserId, targetState: false), null);

        toggle.StatusCode.Should().Be(HttpStatusCode.OK);
        (await toggle.Content.ReadFromJsonAsync<string>()).Should().Be("Feature has been disabled for user");
        (await OverridesOf(featureId, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == false);

        // The gate caches what it decides, so this is the first time this user asks for the feature.
        HttpResponseMessage response = await Client.GetAsync(Routes.Features.GetCurrentOrganization);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Forbidden, "feature.disabled", "This feature isn't enabled for you or your organization.");
    }

    [Fact(DisplayName = "ToggleUserFeatureCommand: switching a feature to the state it's in returns 200 and changes nothing")]
    public async Task ToggleUser_SameState_ReturnsNoChange()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, "Features.FeatureManagement.GetUserFeatures");

        HttpResponseMessage response = await Client.PutAsync(ToggleUser(featureId, admin.UserId, targetState: true), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<string>()).Should().Be("No change: feature already enabled.");
        (await OverridesOf(featureId, admin)).Should().OnlyContain(featureOverride => featureOverride.IsEnabled == true);
    }

    private async Task<FeatureOverride[]> OverridesOf(FeatureId featureId, FeatureAdmin admin)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        FeatureOverride[] overrides = await dbContext
            .GetQueryable<FeatureOverride>()
            .AsNoTracking()
            .Where(featureOverride => featureOverride.FeatureId == featureId && featureOverride.UserId == admin.UserId)
            .ToArrayAsync();

        overrides.Should().NotBeEmpty();

        return overrides;
    }

    private static string KillSwitch(string featureId, bool targetState) =>
        $"{Routes.Features.ToggleKillSwitch.Replace("{featureId}", featureId)}?targetState={targetState}";

    private static string ToggleOrganization(string featureId, string organizationId, bool targetState) =>
        $"{Routes.Features.ToggleOrganization.Replace("{featureId}", featureId).Replace("{organizationId}", organizationId)}?targetState={targetState}";

    private static string ToggleUser(string featureId, string userId, bool targetState) =>
        $"{Routes.Features.ToggleUser.Replace("{featureId}", featureId).Replace("{userId}", userId)}?targetState={targetState}";
}
