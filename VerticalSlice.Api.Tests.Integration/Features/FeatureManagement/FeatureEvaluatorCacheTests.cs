using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The feature gate's kept answers. Each host stands in for one server: its own memory cache, with the distributed cache,
/// the database and the clock shared, as servers share Redis and SQL Server.
/// </summary>
public class FeatureEvaluatorCacheTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly OrganizationId Organization = new(900_001);

    [Fact(DisplayName = "FeatureEvaluator: the kill switch applies at once on the server that set it, and on the others once their hold on the version runs out")]
    public async Task KillSwitch_AppliesAtOnceHere_AndWithinTheHoldElsewhere()
    {
        await using Servers servers = new(factory);
        string feature = await servers.AddFeatureAsync();
        ApplicationUserId user = new(900_001);

        (await servers.A.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();
        (await servers.B.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();

        await servers.ChangeAsync(feature, f => f.SetKillSwitch(true));
        await servers.A.InvalidateAsync(CancellationToken.None);

        (await servers.A.IsEnabledAsync(feature, Organization, user)).Should().BeFalse(because: "the server that saved the change stops using its answers at once");
        (await servers.B.IsEnabledAsync(feature, Organization, user)).Should().BeTrue(because: "another server holds the version it read for a few seconds");

        servers.Clock.Advance(TimeSpan.FromSeconds(6));

        (await servers.B.IsEnabledAsync(feature, Organization, user)).Should().BeFalse(because: "once its hold runs out it reads the new version");
    }

    [Fact(DisplayName = "FeatureEvaluator: a toggle applies at once on the server that set it, and on the others once their hold on the version runs out")]
    public async Task Toggle_AppliesAtOnceHere_AndWithinTheHoldElsewhere()
    {
        await using Servers servers = new(factory);
        string feature = await servers.AddFeatureAsync();
        ApplicationUserId user = new(900_002);

        (await servers.A.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();
        (await servers.B.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();

        await servers.AddOverrideAsync(feature, FeatureScope.User, userId: user, isEnabled: false);
        await servers.B.InvalidateAsync(CancellationToken.None);

        (await servers.B.IsEnabledAsync(feature, Organization, user)).Should().BeFalse();
        (await servers.A.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();

        servers.Clock.Advance(TimeSpan.FromSeconds(6));

        (await servers.A.IsEnabledAsync(feature, Organization, user)).Should().BeFalse();
    }

    [Fact(DisplayName = "FeatureEvaluator: the shared version is read once per hold, not on every gated request")]
    public async Task Version_IsReadOncePerHold()
    {
        await using Servers servers = new(factory);
        string feature = await servers.AddFeatureAsync();

        for (int i = 0; i < 10; i++)
            await servers.A.IsEnabledAsync(feature, Organization, new ApplicationUserId(900_100 + i));

        servers.SharedCache.Reads.Should().Be(1);

        servers.Clock.Advance(TimeSpan.FromSeconds(6));
        await servers.A.IsEnabledAsync(feature, Organization, new ApplicationUserId(900_100));

        servers.SharedCache.Reads.Should().Be(2);
    }

    [Fact(DisplayName = "FeatureEvaluator: a read of the shared version that finishes after an invalidation on the same server doesn't bring the old version back")]
    public async Task SlowVersionRead_DoesNotUndoALocalInvalidation()
    {
        await using Servers servers = new(factory);
        string feature = await servers.AddFeatureAsync();
        ApplicationUserId user = new(900_005);
        IFeatureEvaluator request = servers.A, otherRequest = servers.AnotherRequestOnA();

        (await request.IsEnabledAsync(feature, Organization, user)).Should().BeTrue();
        servers.Clock.Advance(TimeSpan.FromSeconds(6));

        // The read takes the version as it is now, then waits: the invalidation below happens while it's in flight.
        TaskCompletionSource release = servers.SharedCache.HoldNextRead();
        Task<bool> slow = request.IsEnabledAsync(feature, Organization, user);

        await servers.ChangeAsync(feature, f => f.SetKillSwitch(true));
        await otherRequest.InvalidateAsync(CancellationToken.None);
        release.SetResult();

        (await slow).Should().BeFalse(because: "the invalidation's version is newer than the one the slow read brought back");
        (await request.IsEnabledAsync(feature, Organization, user)).Should().BeFalse();
    }

    [Fact(DisplayName = "FeatureEvaluator: each user and organization gets its own answer")]
    public async Task Answers_AreKeptPerUserAndOrganization()
    {
        await using Servers servers = new(factory);
        string feature = await servers.AddFeatureAsync();
        ApplicationUserId off = new(900_003), on = new(900_004);
        OrganizationId closedOrganization = new(900_002);

        await servers.AddOverrideAsync(feature, FeatureScope.User, userId: off, isEnabled: false);
        await servers.AddOverrideAsync(feature, FeatureScope.Organization, organizationId: closedOrganization, isEnabled: false);

        (await servers.A.IsEnabledAsync(feature, Organization, off)).Should().BeFalse();
        (await servers.A.IsEnabledAsync(feature, Organization, on)).Should().BeTrue();
        (await servers.A.IsEnabledAsync(feature, closedOrganization, on)).Should().BeFalse();
        (await servers.A.IsEnabledAsync(feature, null, null)).Should().BeTrue();
    }

    private sealed class Servers : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _a;
        private readonly WebApplicationFactory<Program> _b;
        private readonly List<IServiceScope> _scopes = [];

        public Servers(CustomWebApplicationFactory factory)
        {
            string database = $"feature-evaluator-{Guid.NewGuid():N}";
            _a = Host(factory, database);
            _b = Host(factory, database);
            A = Evaluator(_a);
            B = Evaluator(_b);

            // The rows these tests add would otherwise land on other tests' users.
            foreach (WebApplicationFactory<Program> host in new[] { _a, _b })
                host.Services.GetRequiredService<IConfiguration>()["DevDatabase:Name"].Should().Be(database);
        }

        public TestClock Clock { get; } = new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        public CountingDistributedCache SharedCache { get; } = new();
        public IFeatureEvaluator A { get; }
        public IFeatureEvaluator B { get; }

        /// <summary>A second request on server A: its own scope, the same memory cache.</summary>
        public IFeatureEvaluator AnotherRequestOnA() => Evaluator(_a);

        public async Task<string> AddFeatureAsync()
        {
            string name = $"Tests.EvaluatorCache.{Guid.NewGuid():N}";
            await WithDbAsync(dbContext => dbContext.Add(Feature.Create(group: "Tests", name: name)));

            return name;
        }

        public Task ChangeAsync(string featureName, Action<Feature> change) =>
            WithDbAsync(async dbContext => change(await dbContext.GetQueryable<Feature>().SingleAsync(f => f.Name == featureName)));

        public Task AddOverrideAsync(string featureName, FeatureScope scope, OrganizationId? organizationId = null, ApplicationUserId? userId = null, bool? isEnabled = null) =>
            WithDbAsync(async dbContext =>
            {
                FeatureId featureId = await dbContext.GetQueryable<Feature>().Where(f => f.Name == featureName).Select(f => f.Id).SingleAsync();
                dbContext.Add(FeatureOverride.Create(featureId, scope, organizationId, userId, isEnabled));
            });

        public async ValueTask DisposeAsync()
        {
            foreach (IServiceScope scope in _scopes)
                scope.Dispose();

            await _a.DisposeAsync();
            await _b.DisposeAsync();
        }

        private Task WithDbAsync(Action<IApplicationDbContext> change) =>
            WithDbAsync(dbContext => { change(dbContext); return Task.CompletedTask; });

        private async Task WithDbAsync(Func<IApplicationDbContext, Task> change)
        {
            using IServiceScope scope = _a.Services.CreateScope();
            IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            await change(dbContext);
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }

        // Scoped, as in a request; the scope lives as long as the test, and the memory cache, a singleton, for the host.
        private IFeatureEvaluator Evaluator(WebApplicationFactory<Program> host)
        {
            IServiceScope scope = host.Services.CreateScope();
            _scopes.Add(scope);

            return scope.ServiceProvider.GetRequiredService<IFeatureEvaluator>();
        }

        // The database name goes in last: the factory adds environment variables after UseSetting, and the test
        // .env names the shared database there.
        private WebApplicationFactory<Program> Host(CustomWebApplicationFactory factory, string database) =>
            factory.WithWebHostBuilder(builder => builder
                .ConfigureAppConfiguration((_, configuration) =>
                    configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("DevDatabase:Name", database)]))
                .ConfigureTestServices(services =>
                {
                    services.AddSingleton<IDateTimeService>(Clock);
                    services.AddSingleton<IDistributedCache>(SharedCache);
                }));
    }

    private sealed class TestClock(DateTime start) : IDateTimeService
    {
        public DateTime UtcNow { get; private set; } = start;

        public void Advance(TimeSpan by) => UtcNow += by;
    }

    /// <summary>The cache servers share, counting reads of it.</summary>
    private sealed class CountingDistributedCache : IDistributedCache
    {
        private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

        private TaskCompletionSource? _hold;

        public int Reads { get; private set; }

        /// <summary>The next read takes the value as it is when it starts, then waits until the returned source is set.</summary>
        public TaskCompletionSource HoldNextRead() => _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public byte[]? Get(string key) { Reads++; return _inner.Get(key); }

        public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            Reads++;
            byte[]? value = _inner.Get(key);

            if (Interlocked.Exchange(ref _hold, null) is { } hold)
                await hold.Task;

            return value;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => _inner.Set(key, value, options);
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => _inner.SetAsync(key, value, options, token);
        public void Refresh(string key) => _inner.Refresh(key);
        public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);
        public void Remove(string key) => _inner.Remove(key);
        public Task RemoveAsync(string key, CancellationToken token = default) => _inner.RemoveAsync(key, token);
    }
}
