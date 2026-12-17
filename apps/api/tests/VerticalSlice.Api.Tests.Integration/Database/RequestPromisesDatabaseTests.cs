using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using VerticalSlice.Api.Tests.Integration.Features.Contract;
using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Database;

/// <summary>
/// Every request's promises on the app's real database, which the in-memory provider stands in for everywhere else:
/// its queries are translated to SQL, and its unique indexes and version tokens are enforced. Each successful case is
/// also sent twice at once, and the promise must still hold: one of the two may get a 409, but nothing is saved twice
/// or half-way. See <see cref="RequestPromiseChecker{TRequest}"/> and <c>docs/adr/0010-promises.md</c>.
/// </summary>
[Trait("Category", "Database")]
public sealed class RequestPromisesDatabaseTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    // Fewer than on the in-memory database: each case is a few real round trips. PROMISE_DATABASE_ITERATIONS runs more.
    private static readonly long Iterations =
        long.TryParse(Environment.GetEnvironmentVariable("PROMISE_DATABASE_ITERATIONS"), out long iterations) ? iterations : 3;

    public static TheoryData<string> Requests => RequestPromisesTests.Requests;

    [DatabaseTheory(DisplayName = "Database: a request answers each caller as its promises say, sent once or twice at once")]
    [MemberData(nameof(Requests))]
    public async Task Request_keeps_its_promises_on_a_real_database(string request)
    {
        Type type = RequestPromisesTests.RequestTypes.Single(candidate => candidate.Name == request);
        using PromiseHost host = new(database);

        using (IServiceScope scope = host.Services.CreateScope())
        {
            DatabaseFacade api = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database;
            api.IsRelational().Should().BeTrue($"the API must run on the real database, not {api.ProviderName}");
        }

        RequestPromiseReport report = await RequestPromiseChecker.RunAsync(type, host, Iterations, races: true);

        report.Cases.Should().BePositive();
    }
}
