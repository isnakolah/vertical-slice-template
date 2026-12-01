using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Auth.DTOs;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

public class OrganizationAdminFeatureOverridesTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    [Fact(DisplayName = "Features: Signing up gives the new organization's admin every enabled feature")]
    public async Task SigningUp_CreatesAnOverridePerEnabledFeature()
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        Client.SetBearerToken(await Client.CreateSoloUser(credentials.Email, credentials.Password));

        // Written by a background handler, so wait before reading: /features/me caches what it finds.
        FeatureOverride[] overrides = await WaitForOverridesOf(credentials.Email);

        overrides.Should().OnlyContain(o =>
            o.Scope == FeatureScope.Organization
            && o.OrganizationId != null
            && o.IsEnabled == true);

        HttpResponseMessage response = await Client.GetAsync(Routes.Features.GetCurrentUser);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("data").EnumerateObject()
            .SelectMany(group => group.Value.EnumerateArray())
            .Should().HaveCount(overrides.Length);
    }

    private async Task<FeatureOverride[]> WaitForOverridesOf(string email)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        ApplicationUser user = await dbContext
            .GetQueryable<ApplicationUser>()
            .SingleAsync(user => user.Email.ToLower() == email.ToLower());

        int expected = await dbContext
            .GetQueryable<Feature>()
            .CountAsync(feature => !feature.IsDeprecated && feature.IsEnabled);

        expected.Should().BePositive();

        FeatureOverride[] overrides = [];

        for (int attempt = 0; attempt < 50 && overrides.Length < expected; attempt++)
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
