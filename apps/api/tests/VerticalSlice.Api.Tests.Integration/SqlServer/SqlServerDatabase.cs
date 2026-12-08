using EntityFramework.Exceptions.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.SqlServer;

/// <summary>
/// A <c>[Fact]</c> that runs only when <c>SQLSERVER_TESTS_CONNECTION</c> holds a connection string to a SQL Server
/// the tests may create databases on, and is skipped otherwise. The rest of the suite uses the in-memory provider,
/// which enforces no unique index, foreign key or concurrency token: these tests cover what only a real server shows.
/// </summary>
/// <remarks>
/// Locally: <c>docker run -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=Your_password123 -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest</c>,
/// then <c>SQLSERVER_TESTS_CONNECTION="Server=127.0.0.1,1433;User Id=sa;Password=Your_password123;TrustServerCertificate=True" dotnet test --filter Category=SqlServer</c>.
/// CI runs them in the <c>sql-server</c> job of <c>.github/workflows/api.yml</c>.
/// </remarks>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "SQLSERVER_TESTS_CONNECTION";

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to run the SQL Server tests.";
    }
}

/// <summary>
/// A database of its own on the server <see cref="SqlServerFactAttribute.ConnectionVariable"/> names, created by the
/// app's migrations and dropped afterwards. Without the variable it does nothing, and every test using it is skipped.
/// </summary>
public sealed class SqlServerDatabase : IAsyncLifetime
{
    private readonly string? _server = Environment.GetEnvironmentVariable(SqlServerFactAttribute.ConnectionVariable);

    /// <summary>The connection string to this fixture's database.</summary>
    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server))
            return;

        ConnectionString = new SqlConnectionStringBuilder(_server)
        {
            InitialCatalog = $"verticalslice-sqltests-{Guid.NewGuid():N}",
        }.ConnectionString;

        await using ApplicationDbContext context = NewContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_server))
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
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(ConnectionString)
                .UseExceptionProcessor()
                .Options,
            new FixedClock(),
            new NoEvents(),
            TestUser.Nobody);

    private sealed class FixedClock : IDateTimeService
    {
        public DateTime UtcNow => new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
    }

    private sealed class NoEvents : IEventPublisher
    {
        public Task Publish(INotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
