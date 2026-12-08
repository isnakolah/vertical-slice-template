using System.Collections.Frozen;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using VerticalSlice.Api.Features.FeatureManagement;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// How a server holds the flags: every saved change moves the version on, every server picks it up at its next poll,
/// a gated request reads memory only, and a store that can't be read leaves the last snapshot, or the declared defaults
/// with readiness failing until a first load succeeds.
/// </summary>
public class FeatureSnapshotTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private const string Ready = "/health/ready";

    [Fact(DisplayName = "Flag snapshot: saving a feature or an override moves the version on")]
    public async Task SavingFlagConfiguration_ChangesTheVersion()
    {
        await using WebApplicationFactory<Program> host = Host($"version-{Guid.NewGuid():N}");
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(host.Services, FeatureAdmin.GatedKey);
        Guid start = await VersionOf(host.Services);

        await Save(host.Services, async db => (await db.GetQueryable<Feature>().SingleAsync(f => f.Id == featureId)).Disable());
        Guid afterFeature = await VersionOf(host.Services);

        await Save(host.Services, db =>
        {
            db.Add(FeatureOverride.Create(featureId, FeatureScope.System, isEnabled: true));
            return Task.CompletedTask;
        });
        Guid afterOverride = await VersionOf(host.Services);

        new[] { start, afterFeature, afterOverride }.Should().OnlyHaveUniqueItems();
    }

    [Fact(DisplayName = "Flag snapshot: a change saved through one server reaches another within its poll interval")]
    public async Task TwoServers_ConvergeWithinThePollInterval()
    {
        string database = $"converge-{Guid.NewGuid():N}";
        await using WebApplicationFactory<Program> writer = Host(database);
        await using WebApplicationFactory<Program> reader = Host(database, pollInterval: TimeSpan.FromMilliseconds(100));
        FeatureId featureId = await FeatureAdmin.FeatureIdOf(writer.Services, FeatureAdmin.GatedKey);
        IFeatureSnapshot readerFlags = reader.Services.GetRequiredService<IFeatureSnapshot>();

        readerFlags.Current.Features[FeatureAdmin.GatedKey].IsKillSwitch.Should().BeFalse();

        // Saved on the writer's database alone: nothing tells the reader but the version row.
        await Save(writer.Services, async db => (await db.GetQueryable<Feature>().SingleAsync(f => f.Id == featureId)).SetKillSwitch(true));

        Stopwatch waited = Stopwatch.StartNew();
        while (!readerFlags.Current.Features[FeatureAdmin.GatedKey].IsKillSwitch && waited.Elapsed < TimeSpan.FromSeconds(10))
            await Task.Delay(50);

        readerFlags.Current.Features[FeatureAdmin.GatedKey].IsKillSwitch.Should().BeTrue(because: "the reader polls the version row and reloads when it moved");
    }

    [Fact(DisplayName = "Flag snapshot: the feature gate reads memory only, never the database")]
    public void Gate_TakesNoDatabaseDependency()
    {
        Type[] dependencies = typeof(FeatureGateFilter<>).GetConstructors().Single().GetParameters().Select(p => p.ParameterType).ToArray();

        dependencies.Should().Contain(typeof(IFeatureSnapshot));
        dependencies.Should().NotContain(type => type == typeof(IApplicationDbContext)
            || type.IsAssignableTo(typeof(DbContext))
            || type == typeof(IFeatureConfigurationSource)
            || type == typeof(IFeatureSnapshotLoader));
    }

    [Fact(DisplayName = $"Flag snapshot: until a first load, {Ready} → 503 and flags answer with their declared default; after it, 200")]
    public async Task BeforeTheFirstLoad_ReadinessFails_AndDefaultsApply()
    {
        FakeSource source = new() { Available = false };
        await using WebApplicationFactory<Program> host = Host($"ready-{Guid.NewGuid():N}", source: source);
        HttpClient client = host.CreateClient();

        HttpResponseMessage notReady = await client.GetAsync(Ready);
        JsonElement body = await notReady.Content.ReadFromJsonAsync<JsonElement>();
        await FeatureAdmin.SignUp(client, host.Services);
        // An operational flag: on by default, so a store that can't be read doesn't take the endpoint down.
        HttpResponseMessage gated = await client.GetAsync(Routes.Todos.Collection);

        source.Available = true;
        await host.Services.GetRequiredService<IFeatureSnapshotLoader>().ReloadAsync(CancellationToken.None);
        HttpResponseMessage ready = await client.GetAsync(Ready);

        notReady.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.GetProperty("code").GetString().Should().Be("feature.not_loaded");
        gated.StatusCode.Should().Be(HttpStatusCode.OK);
        ready.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact(DisplayName = "Flag snapshot: a store that fails after the first load leaves the snapshot this server has")]
    public async Task AfterTheFirstLoad_AFailedReload_KeepsTheSnapshot()
    {
        FakeSource source = new() { Available = true };
        await using WebApplicationFactory<Program> host = Host($"keep-{Guid.NewGuid():N}", source: source);
        IFeatureSnapshot flags = host.Services.GetRequiredService<IFeatureSnapshot>();
        FeatureSnapshot loaded = flags.Current;

        source.Available = false;
        await host.Services.GetRequiredService<IFeatureSnapshotLoader>().ReloadAsync(CancellationToken.None);

        loaded.IsLoaded.Should().BeTrue();
        flags.Current.Should().BeSameAs(loaded);
        (await host.CreateClient().GetAsync(Ready)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private WebApplicationFactory<Program> Host(string database, TimeSpan? pollInterval = null, FakeSource? source = null) =>
        factory.WithOwnDatabase(
            database,
            new Dictionary<string, string?>
            {
                ["FeatureFlags:PollJitter"] = "00:00:00",
                ["FeatureFlags:PollInterval"] = (pollInterval ?? TimeSpan.FromSeconds(5)).ToString(),
            },
            builder =>
            {
                if (source is not null)
                    builder.ConfigureTestServices(services => services.AddSingleton<IFeatureConfigurationSource>(source));
            });

    private static async Task<Guid> VersionOf(IServiceProvider services)
    {
        using IServiceScope scope = services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()
            .GetQueryable<FeatureConfigurationVersion>()
            .AsNoTracking()
            .Select(version => version.Token)
            .SingleAsync();
    }

    private static async Task Save(IServiceProvider services, Func<IApplicationDbContext, Task> change)
    {
        using IServiceScope scope = services.CreateScope();
        IApplicationDbContext db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        await change(db);

        (await db.SaveChangesOrErrorAsync(CancellationToken.None)).Should().BeNull();
    }

    /// <summary>A flag store that can be made to fail, standing in for a database that doesn't answer.</summary>
    private sealed class FakeSource : IFeatureConfigurationSource
    {
        public volatile bool Available;

        private static readonly FeatureSnapshot Empty = new(Guid.NewGuid(), FrozenDictionary<string, FeatureRuleSet>.Empty);

        private FeatureErrors.ConfigurationUnavailable Down => new(new TimeoutException("The test made the flag store unavailable."));

        public Task<Outcome<Guid, FeatureErrors.ConfigurationUnavailable>> ReadVersionAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Outcome<Guid, FeatureErrors.ConfigurationUnavailable>>(Available ? Empty.Version : Down);

        public Task<Outcome<FeatureSnapshot, FeatureErrors.ConfigurationUnavailable>> ReadSnapshotAsync(CancellationToken cancellationToken) =>
            Task.FromResult<Outcome<FeatureSnapshot, FeatureErrors.ConfigurationUnavailable>>(Available ? Empty with { } : Down);
    }
}
