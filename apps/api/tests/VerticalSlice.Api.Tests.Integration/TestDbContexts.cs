using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// <see cref="ApplicationDbContext"/>s built without the web host, for tests that translate queries or use the
/// in-memory provider. Each has a signed-in user, because the tenant query filter needs one to scope to.
/// </summary>
internal static class TestDbContexts
{
    /// <summary>
    /// On the app's database provider, for reading the model and translating queries to SQL with <c>ToQueryString()</c>.
    /// Nothing opens a connection.
    /// </summary>
    public static ApplicationDbContext Relational(ICurrentUserService? user = null) =>
        new(UseProvider(new DbContextOptionsBuilder<ApplicationDbContext>()).Options, null!, null!, user ?? TestUser.SignedIn(1));

    /// <summary>The app's database provider, with a connection string it can read and nothing ever connects to.</summary>
    public static DbContextOptionsBuilder<ApplicationDbContext> UseProvider(DbContextOptionsBuilder<ApplicationDbContext> options) =>
#if (UseSqlServer)
        options.UseSqlServer("Server=unused");
#elif (UsePostgres)
        options.UseNpgsql("Host=unused");
#elif (UseSqlite)
        options.UseSqlite("Data Source=unused");
#endif

    /// <summary>A fresh in-memory database.</summary>
    public static ApplicationDbContext InMemory(ICurrentUserService? user = null) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, null!, null!, user ?? TestUser.SignedIn(1));

    /// <summary>
    /// A fresh in-memory database that code under test can save to with <c>SaveChangesOrErrorAsync</c>: audit fields
    /// are stamped with <paramref name="clock"/>'s time, and domain events are dropped instead of published.
    /// </summary>
    public static ApplicationDbContext InMemorySavable(IDateTimeService clock, ICurrentUserService? user = null) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, clock, new NoEvents(), user ?? TestUser.SignedIn(1));

    private sealed class NoEvents : IEventPublisher
    {
        public Task Publish(INotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>The signed-in user, or nobody, for a context built in a test.</summary>
internal sealed class TestUser(ApplicationUserId userId) : ICurrentUserService
{
    public static TestUser SignedIn(int userId) => new(new ApplicationUserId(userId));

    /// <summary>No signed-in user, as in a background job or before sign-in.</summary>
    public static TestUser Nobody => new(default);

    public ApplicationUserId UserId { get; } = userId;
    public string Name => "Test User";
    public string Email => "test@example.com";
    public OrganizationId OrganizationId => default;
    public IEnumerable<RoleId> RolesIDs => [];
}
