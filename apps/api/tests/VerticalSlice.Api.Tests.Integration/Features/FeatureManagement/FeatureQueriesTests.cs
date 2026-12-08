using VerticalSlice.Api.Features.UserManagement;
using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The four feature queries. Each looks up whom it's asked about, so someone who doesn't exist is an error rather than
/// an empty feature list: <c>UserErrors.NotFound</c>, <c>OrganizationErrors.NotFound</c>, or, for the
/// signed-in user, <c>CurrentUserErrors.NotFound</c>.
/// </summary>
public class FeatureQueriesTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "GetUserFeaturesQuery: a user's overrides return 200, grouped by area")]
    public async Task GetUser_ReturnsGroupedFeatures()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        string featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await Client.PutAsJsonAsync(Routes.Features.UserState.Replace("{featureId}", featureId).Replace("{userId}", admin.UserId), new { Enabled = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.User.Replace("{userId}", admin.UserId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement data = (await response.Content.ReadFromJsonAsync<JsonElement>());
        JsonElement feature = data.GetProperty("Todos").EnumerateArray().Should().ContainSingle().Subject;

        feature.GetProperty("name").GetString().Should().Be(FeatureAdmin.GatedKey);
        feature.GetProperty("group").GetString().Should().Be("Todos");
        feature.GetProperty("scope").GetString().Should().Be("User");
    }

    [Fact(DisplayName = "GetUserFeaturesQuery: a new user has no overrides: an empty object")]
    public async Task GetUser_NewUser_HasNoOverrides()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.User.Replace("{userId}", admin.UserId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateObject().Should().BeEmpty(
            because: "sign-up no longer seeds overrides: each flag's own state applies until someone sets one");
    }

    [Fact(DisplayName = "GetUserFeaturesQuery: an unknown user returns a 404 problem with user.not_found")]
    public async Task GetUser_UnknownUser_ReturnsNotFoundProblem()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.User.Replace("{userId}", FakeData.UnknownId));

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "user.not_found", "User not found");
    }

    [Fact(DisplayName = "GetCurrentUserFeaturesQuery: asking twice returns the same features, the second time from the cache")]
    public async Task GetCurrentUser_Twice_ReadsTheCache()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage first = await Client.GetAsync(Routes.Features.CurrentUser);
        HttpResponseMessage second = await Client.GetAsync(Routes.Features.CurrentUser);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await second.Content.ReadFromJsonAsync<JsonElement>()).ToString()
            .Should().Be((await first.Content.ReadFromJsonAsync<JsonElement>()).ToString());
    }

    [Fact(DisplayName = "GetCurrentUserFeaturesQuery: a signed-in user who was deleted returns a 401 problem with current_user.not_found")]
    public async Task GetCurrentUser_DeletedUser_ReturnsUnauthorizedProblem()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);

        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            ApplicationUser user = await dbContext.GetQueryable<ApplicationUser>().SingleAsync(user => user.Id == admin.UserId);

            // Soft-deleted: the token stays valid, but the user is gone.
            dbContext.Delete(user);
            (await dbContext.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
        }

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.CurrentUser);

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.Unauthorized, "current_user.not_found", "Account no longer exists");
    }

    [Fact(DisplayName = "GetOrganizationFeaturesQuery: an unknown organization returns a 404 problem with organization.not_found")]
    public async Task GetOrganization_UnknownOrganization_ReturnsNotFoundProblem()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.Organization.Replace("{organizationId}", FakeData.UnknownId));

        await FeatureAdmin.ShouldBeProblem(response, HttpStatusCode.NotFound, "organization.not_found", "Organization not found");
    }

    [Fact(DisplayName = "GetCurrentOrganizationFeaturesQuery: the organization's own overrides return 200, grouped by area")]
    public async Task GetCurrentOrganization_ReturnsTheOrganizationsOverrides()
    {
        FeatureAdmin admin = await FeatureAdmin.SignUp(Client, _factory.Services);
        string featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await Client.PutAsJsonAsync(Routes.Features.OrganizationState.Replace("{featureId}", featureId).Replace("{organizationId}", admin.OrganizationId), new { Enabled = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.CurrentOrganization);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement data = (await response.Content.ReadFromJsonAsync<JsonElement>());
        JsonElement feature = data.GetProperty("Todos").EnumerateArray().Should().ContainSingle().Subject;

        feature.GetProperty("name").GetString().Should().Be(FeatureAdmin.GatedKey);
        feature.GetProperty("scope").GetString().Should().Be("Organization");
        feature.TryGetProperty("userId", out _).Should().BeFalse(because: "an organization's override belongs to no user");
    }
}
