#if (UseSqlServer)
using EntityFramework.Exceptions.SqlServer;
using Microsoft.Data.SqlClient;
#elif (UsePostgres)
using EntityFramework.Exceptions.PostgreSQL;
using Npgsql;
#elif (UseSqlite)
using EntityFramework.Exceptions.Sqlite;
#endif
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Database;

#if (UseSqlite)
/// <summary>
/// A <c>[Fact]</c> against a real database. On SQLite it always runs, on a file of its own in the temp folder. The rest
/// of the suite uses the in-memory provider, which enforces no unique index, foreign key or concurrency token: these
/// tests cover what only a real database shows.
/// </summary>
public sealed class DatabaseFactAttribute : FactAttribute;

/// <summary>A <c>[Theory]</c> against a real database, run as <see cref="DatabaseFactAttribute"/> is.</summary>
public sealed class DatabaseTheoryAttribute : TheoryAttribute;
#else
/// <summary>
/// A <c>[Fact]</c> that runs only when <c>DATABASE_TESTS_CONNECTION</c> holds a connection string to a server the tests
/// may create databases on, and is skipped otherwise. The rest of the suite uses the in-memory provider, which enforces
/// no unique index, foreign key or concurrency token: these tests cover what only a real database shows.
/// </summary>
/// <remarks>
#if (UseSqlServer)
/// Locally: <c>docker run -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=Your_password123 -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest</c>,
/// then <c>DATABASE_TESTS_CONNECTION="Server=127.0.0.1,1433;User Id=sa;Password=Your_password123;TrustServerCertificate=True" dotnet test --filter Category=Database</c>.
#elif (UsePostgres)
/// Locally: <c>docker run -e POSTGRES_PASSWORD=Your_password123 -p 5432:5432 -d postgres:17</c>,
/// then <c>DATABASE_TESTS_CONNECTION="Host=127.0.0.1;Port=5432;Username=postgres;Password=Your_password123" dotnet test --filter Category=Database</c>.
#endif
/// CI runs them in the <c>database</c> job of <c>.github/workflows/api.yml</c>.
/// </remarks>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestDatabase.ConnectionVariable)))
            Skip = $"Set {TestDatabase.ConnectionVariable} to run the tests against a real database.";
    }
}

/// <summary>A <c>[Theory]</c> against a real database, run or skipped as <see cref="DatabaseFactAttribute"/> is.</summary>
public sealed class DatabaseTheoryAttribute : TheoryAttribute
{
    public DatabaseTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestDatabase.ConnectionVariable)))
            Skip = $"Set {TestDatabase.ConnectionVariable} to run the tests against a real database.";
    }
}
#endif

/// <summary>
/// A database of its own, created by the app's migrations and dropped afterwards. Without a server to put it on, it
/// does nothing, and every test using it is skipped.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    /// <summary>The variable naming the server the tests may create databases on. SQLite needs none.</summary>
    public const string ConnectionVariable = "DATABASE_TESTS_CONNECTION";

    private readonly string? _server = Environment.GetEnvironmentVariable(ConnectionVariable);
    private readonly string _name = $"verticalslice_tests_{Guid.NewGuid():N}";

    /// <summary>The connection string to this fixture's database.</summary>
    public string ConnectionString { get; private set; } = "";

#if (UseSqlite)
    private bool IsAvailable => true;
#else
    private bool IsAvailable => !string.IsNullOrWhiteSpace(_server);
#endif

    public async Task InitializeAsync()
    {
        if (!IsAvailable)
            return;

#if (UseSqlServer)
        ConnectionString = new SqlConnectionStringBuilder(_server) { InitialCatalog = _name }.ConnectionString;
#elif (UsePostgres)
        ConnectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _name }.ConnectionString;
#elif (UseSqlite)
        ConnectionString = $"Data Source={Path.Combine(Path.GetTempPath(), _name + ".db")}";
#endif

        await using ApplicationDbContext context = NewContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable)
            return;

        await using ApplicationDbContext context = NewContext();
        await context.Database.EnsureDeletedAsync();
    }

    /// <summary>
    /// A context as the app builds one, including <c>UseExceptionProcessor</c>, so <c>SaveChangesOrErrorAsync</c> sees
    /// the same exceptions it does in production. No user is signed in, so audit columns stay empty and no row needs
    /// a user to exist first.
    /// </summary>
    public ApplicationDbContext NewContext() =>
        new(
            UseIn(new DbContextOptionsBuilder<ApplicationDbContext>()).Options,
            new FixedClock(),
            new NoEvents(),
            TestUser.Nobody);

    /// <summary>
    /// Points options at this database, on the app's provider and with <c>UseExceptionProcessor</c>, as the app sets
    /// them: for a host of the API that runs on it.
    /// </summary>
    public TBuilder UseIn<TBuilder>(TBuilder options) where TBuilder : DbContextOptionsBuilder
    {
#if (UseSqlServer)
        options.UseSqlServer(ConnectionString).UseExceptionProcessor();
#elif (UsePostgres)
        options.UseNpgsql(ConnectionString).UseExceptionProcessor();
#elif (UseSqlite)
        options.UseSqlite(ConnectionString).UseExceptionProcessor();
#endif
        return options;
    }

    private sealed class FixedClock : IDateTimeService
    {
        public DateTime UtcNow => new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
    }

    private sealed class NoEvents : IEventPublisher
    {
        public Task Publish(INotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
