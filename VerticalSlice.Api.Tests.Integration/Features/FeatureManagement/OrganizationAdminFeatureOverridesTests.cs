using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Tests.Integration.Web;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

public class OrganizationAdminFeatureOverridesTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "Features: Signing up gives the new organization's admin every enabled feature")]
    public async Task SigningUp_CreatesAnOverridePerEnabledFeature()
    {
        var credentials = FakeData.FakeLoginWithEmailPasswordRequestDto.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(credentials.Email, credentials.Password));

        // Written by a background handler, so wait before reading: /features/me caches what it finds.
        var overrides = await WaitForOverridesOf(credentials.Email);

        overrides.Should().OnlyContain(o =>
            o.Scope == FeatureScope.Organization
            && o.OrganizationId != null
            && o.IsEnabled == true);

        var response = await Client.GetAsync(Routes.Features.GetCurrentUser);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("data").EnumerateObject()
            .SelectMany(group => group.Value.EnumerateArray())
            .Should().HaveCount(overrides.Length);
    }

    private async Task<FeatureOverride[]> WaitForOverridesOf(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var user = await dbContext
            .GetQueryable<ApplicationUser>()
            .SingleAsync(user => user.Email.ToLower() == email.ToLower());

        var expected = await dbContext
            .GetQueryable<Feature>()
            .CountAsync(feature => !feature.IsDeprecated && feature.IsEnabled);

        expected.Should().BePositive();

        FeatureOverride[] overrides = [];

        for (var attempt = 0; attempt < 50 && overrides.Length < expected; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));

            overrides = await dbContext
                .GetQueryable<FeatureOverride>()
                .AsNoTracking()
                .Where(o => o.UserId == user.Id)
                .ToArrayAsync();
        }

        overrides.Should().HaveCount(expected);

        return overrides;
    }
}
