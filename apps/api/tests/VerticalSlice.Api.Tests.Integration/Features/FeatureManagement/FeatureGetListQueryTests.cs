using System.Net;
using System.Text.Json;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>GET /features: every feature with its settings, for a system admin only.</summary>
public class FeatureGetListQueryTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "FeatureGetListQuery: a system admin sees a feature with its state and the overrides set on it")]
    public async Task SystemAdmin_SeesTheFeatureWithItsOverrides()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);
        string featureId = await FeatureAdmin.FeatureIdOf(_factory.Services, FeatureAdmin.GatedKey);
        (await admin.Client.PutAsJsonAsync(OrganizationState(featureId, admin.OrganizationId), new { Enabled = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Routes.Features.Collection}?q={Uri.EscapeDataString(FeatureAdmin.GatedKey)}&limit=100");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement page = await response.Content.ReadFromJsonAsync<JsonElement>();
        // Hosts starting together on the shared database can each register the key: find the row the toggle wrote to.
        JsonElement feature = page.GetProperty("data").EnumerateArray()
            .Should().ContainSingle(feature => feature.GetProperty("id").GetString() == featureId).Subject;

        feature.GetProperty("name").GetString().Should().Be(FeatureAdmin.GatedKey);
        feature.GetProperty("killSwitch").GetBoolean().Should().BeFalse();
        feature.GetProperty("deprecated").GetBoolean().Should().BeFalse();
        // Other tests share the database and set overrides too: at least this one is counted.
        feature.GetProperty("organizationOverrides").GetInt32().Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact(DisplayName = "FeatureGetListQuery: deprecated=false leaves every deprecated feature out")]
    public async Task NotDeprecated_LeavesDeprecatedFeaturesOut()
    {
        TestAccount admin = await TestAccount.SignUpSystemAdminAsync(_factory);

        HttpResponseMessage response = await admin.Client.GetAsync($"{Routes.Features.Collection}?deprecated=false&limit=100");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonElement page = await response.Content.ReadFromJsonAsync<JsonElement>();
        page.GetProperty("data").EnumerateArray().Should().NotBeEmpty()
            .And.OnlyContain(feature => !feature.GetProperty("deprecated").GetBoolean());
    }

    [Fact(DisplayName = "FeatureGetListQuery: anyone but a system admin gets a 403 problem with request.forbidden")]
    public async Task NotSystemAdmin_ReturnsForbiddenProblem()
    {
        await FeatureAdmin.SignUp(Client, _factory.Services);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.Collection);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("request.forbidden");
    }

    private static string OrganizationState(string featureId, string organizationId) =>
        Routes.Features.OrganizationState
            .Replace("{featureId}", featureId)
            .Replace("{organizationId}", organizationId);
}
