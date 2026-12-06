using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>A signed-up organization admin whose feature overrides are in place, for the feature tests.</summary>
internal sealed record FeatureAdmin(ApplicationUserId UserId, OrganizationId OrganizationId)
{
    /// <summary>
    /// Signs up a new user on <paramref name="client"/> and waits for the background handler that gives the new
    /// organization's admin an override for every enabled feature.
    /// </summary>
    public static async Task<FeatureAdmin> SignUp(HttpClient client, IServiceProvider services)
    {
        LoginWithEmailPasswordRequestDTO credentials = FakeData.FakeLoginWithEmailPasswordRequestDTO.Generate();
        client.SetBearerToken(await client.CreateSoloUser(credentials.Email, credentials.Password));

        using IServiceScope scope = services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        ApplicationUser user = await dbContext
            .GetQueryable<ApplicationUser>()
            .AsNoTracking()
            .SingleAsync(user => user.Email.ToLower() == credentials.Email.ToLower());

        OrganizationUser membership = await dbContext
            .GetQueryable<OrganizationUser>()
            .AsNoTracking()
            .SingleAsync(organizationUser => organizationUser.UserId == user.Id);

        int expected = await dbContext
            .GetQueryable<Feature>()
            .CountAsync(feature => !feature.IsDeprecated && feature.IsEnabled);

        int overrides = 0;

        for (int attempt = 0; attempt < 50 && overrides < expected; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));

            overrides = await dbContext
                .GetQueryable<FeatureOverride>()
                .AsNoTracking()
                .CountAsync(featureOverride => featureOverride.UserId == user.Id);
        }

        overrides.Should().Be(expected, because: "the admin's overrides are set up in the background after sign-up");

        return new FeatureAdmin(user.Id, membership.OrganizationId);
    }

    /// <summary>The ID of the feature with <paramref name="key"/>, the row the feature gate reads.</summary>
    public static async Task<FeatureId> FeatureIdOf(IServiceProvider services, string key)
    {
        using IServiceScope scope = services.CreateScope();
        IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // FeatureEvaluator reads the first feature with the name, so this does too: hosts starting together on the
        // shared in-memory database can each register it.
        Feature feature = await dbContext
            .GetQueryable<Feature>()
            .AsNoTracking()
            .FirstAsync(feature => feature.Name == key);

        return feature.Id;
    }

    /// <summary>Asserts <paramref name="response"/> is the problem the errors-as-values pipeline writes for an error.</summary>
    public static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code, string title)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be((int)status);
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("title").GetString().Should().Be(title);
        problem.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace().And.NotBe(title, because: "detail says what happened this time");
        problem.TryGetProperty("success", out _).Should().BeFalse(because: "problem details carry no envelope fields");
        problem.TryGetProperty("timestamp", out _).Should().BeFalse(because: "problem details carry no envelope fields");
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
