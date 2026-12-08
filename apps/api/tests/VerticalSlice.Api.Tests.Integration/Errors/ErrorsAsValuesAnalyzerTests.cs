using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace VerticalSlice.Api.Tests.Integration.Errors;

/// <summary>ET0007–ET0013: failure stays a value on a request's path, only adapters catch, no lookup hides a miss as null, and no feature builds an HTTP result.</summary>
public class ErrorsAsValuesAnalyzerTests
{
    private const string Usings = """
        using System.Threading;
        using System.Threading.Tasks;
        using System.Linq;

        """;

    [Fact(DisplayName = "ET0007: a request handler returning anything but an Outcome is an error")]
    public async Task HandlerWithoutOutcome_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public sealed record Request;

            public sealed class Handler : IRequestHandler<Request, string>
            {
                public Task<string> HandleAsync(Request request, CancellationToken cancellationToken) => Task.FromResult("");
            }
            """);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0007");
    }

    [Fact(DisplayName = "ET0007: a request handler returning an Outcome is accepted")]
    public async Task HandlerWithOutcome_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public sealed record Request;

            public sealed class Handler : IRequestHandler<Request, Outcome<string, TodoErrors.NotFound>>
            {
                public Task<Outcome<string, TodoErrors.NotFound>> HandleAsync(Request request, CancellationToken cancellationToken) =>
                    Task.FromResult<Outcome<string, TodoErrors.NotFound>>("");
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0008: throwing in a handler is an error")]
    public async Task ThrowInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("throw new System.InvalidOperationException(\"no\");"));

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0008");
    }

    [Fact(DisplayName = "ET0008: throwing in a lambda inside a handler is an error")]
    public async Task ThrowInHandlerLambda_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            System.Func<int> f = () => throw new System.InvalidOperationException("no");
            return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(f().ToString());
            """));

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0008");
    }

    [Fact(DisplayName = "ET0008: any method returning an Outcome may not throw, wherever it lives")]
    public async Task ThrowInOutcomeMethod_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public static class Domain
            {
                public static Outcome<string, TodoErrors.NotFound> Find(int id) =>
                    id > 0 ? "found" : throw new System.ArgumentOutOfRangeException(nameof(id));
            }
            """);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0008");
    }

    [Fact(DisplayName = "ET0008: UnreachableException may be thrown, for a state the code rules out")]
    public async Task ThrowUnreachable_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("throw new System.Diagnostics.UnreachableException();"));

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0008: code off a request's path may still throw")]
    public async Task ThrowOffPath_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public static class Startup
            {
                public static string Require(string? value) => value ?? throw new System.InvalidOperationException("missing");
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0009: catching in a handler is an error")]
    public async Task CatchInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            try { return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(""); }
            catch (System.Exception) { return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(""); }
            """));

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0009");
    }

    [Fact(DisplayName = "ET0009: an [ErrorAdapter] member may catch, and return the failure as an error")]
    public async Task CatchInAdapter_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public static class Adapter
            {
                [ErrorAdapter]
                public static Outcome<int, TodoErrors.NotFound> Parse(string text)
                {
                    try { return int.Parse(text, System.Globalization.CultureInfo.InvariantCulture); }
                    catch (System.FormatException) { return new TodoErrors.NotFound(default); }
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0009: try/finally without a catch is accepted")]
    public async Task TryFinally_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            try { return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(""); }
            finally { }
            """));

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0010: First/Single in a handler is an error, naming the adapter to use")]
    public async Task FirstInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            int first = new[] { 1 }.First();
            return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(first.ToString());
            """));

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain("FirstOrErrorAsync");
    }

    [Fact(DisplayName = "ET0010: SaveChangesAsync in a handler is an error, naming SaveChangesOrErrorAsync")]
    public async Task SaveChangesInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public sealed record Request;

            public sealed class Handler(IApplicationDbContext dbContext) : IRequestHandler<Request, Outcome<string, TodoErrors.NotFound>>
            {
                public async Task<Outcome<string, TodoErrors.NotFound>> HandleAsync(Request request, CancellationToken cancellationToken)
                {
                    await dbContext.SaveChangesAsync(cancellationToken);
                    return "";
                }
            }
            """);

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain("SaveChangesOrErrorAsync");
    }

    [Theory(DisplayName = "ET0010: a direct IDistributedCache call anywhere but an adapter is an error, naming the adapter")]
    [InlineData("await cache.GetStringAsync(\"k\");", "GetStringOrErrorAsync")]
    [InlineData("await cache.SetStringAsync(\"k\", \"v\");", "SetStringOrErrorAsync")]
    [InlineData("await cache.RemoveAsync(\"k\");", "RemoveOrErrorAsync")]
    public async Task CacheCallOutsideAnAdapter_IsReported(string call, string replacement)
    {
        // A plain service, not a handler: a store that's down faults whoever calls it.
        ImmutableArray<Diagnostic> diagnostics = await Analyze($$"""
            using Microsoft.Extensions.Caching.Distributed;

            public sealed class Service(IDistributedCache cache)
            {
                public async Task RunAsync()
                {
                    {{call}}
                }
            }
            """);

        diagnostics.Should().ContainSingle().Which.GetMessage().Should().Contain(replacement);
    }

    [Fact(DisplayName = "ET0010: a cache call inside an [ErrorAdapter] member is allowed")]
    public async Task CacheCallInAnAdapter_IsAllowed()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            using Microsoft.Extensions.Caching.Distributed;

            public sealed class Service(IDistributedCache cache)
            {
                [ErrorAdapter]
                public async Task<string?> ReadAsync()
                {
                    try
                    {
                        return await cache.GetStringAsync("k");
                    }
                    catch (TimeoutException)
                    {
                        return null;
                    }
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0012: FirstOrDefault in a handler is an error, naming FirstOrError")]
    public async Task FirstOrDefaultInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            int first = new[] { 1 }.FirstOrDefault();
            return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(first.ToString());
            """));

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d => d.Id == "ET0012" && d.GetMessage().Contains("FirstOrError"));
    }

    [Fact(DisplayName = "ET0012: SingleOrDefault in feature code off the request path is an error too")]
    public async Task SingleOrDefaultInFeatureService_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            namespace VerticalSlice.Api.Features.Orders
            {
                public sealed class Lookup
                {
                    public int Pick(int[] values) => values.SingleOrDefault(value => value > 1);
                }
            }
            """);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0012");
    }

    [Fact(DisplayName = "ET0012: FirstOrDefault inside an expression tree (a SQL projection) is accepted")]
    public async Task FirstOrDefaultInExpressionTree_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            IQueryable<int[]> rows = new[] { new[] { 1 } }.AsQueryable();
            IQueryable<int> firsts = rows.Select(row => row.FirstOrDefault());
            return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(firsts.Expression.ToString());
            """));

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0012: code outside features and off the request path may still use FirstOrDefault")]
    public async Task FirstOrDefaultOffPath_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public static class Startup
            {
                public static int Pick(int[] values) => values.FirstOrDefault();
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0012: an [ErrorAdapter] member may use FirstOrDefault, and return the miss as an error")]
    public async Task FirstOrDefaultInAdapter_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            namespace VerticalSlice.Api.Features.Orders
            {
                public static class Adapter
                {
                    [ErrorAdapter]
                    public static Outcome<string, TodoErrors.NotFound> Pick(string?[] values) =>
                        values.FirstOrDefault() is { } value ? value : new TodoErrors.NotFound(default);
                }
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0011: a validated request's outcome without RequestErrors.Invalid is an error")]
    public async Task ValidatedWithoutInvalid_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Validated("Outcome<string, TodoErrors.NotFound>"));

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0011");
    }

    [Fact(DisplayName = "ET0011: a validated request's outcome listing RequestErrors.Invalid is accepted")]
    public async Task ValidatedWithInvalid_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Validated("Outcome<string, TodoErrors.NotFound, RequestErrors.Invalid>"));

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ET0013: TypedResults in a handler is an error: handlers return values, the route decides the status")]
    public async Task TypedResultsInHandler_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze(Handler("""
            Microsoft.AspNetCore.Http.IResult result = Microsoft.AspNetCore.Http.TypedResults.Ok("done");
            return Task.FromResult<Outcome<string, TodoErrors.NotFound>>(result.ToString()!);
            """));

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d => d.Id == "ET0013" && d.GetMessage().Contains("TypedResults.Ok"));
    }

    [Fact(DisplayName = "ET0013: Results in feature code off the request path is an error too")]
    public async Task ResultsInFeatureService_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            namespace VerticalSlice.Api.Features.Orders
            {
                public static class Responses
                {
                    public static Microsoft.AspNetCore.Http.IResult Gone() => Microsoft.AspNetCore.Http.Results.NoContent();
                }
            }
            """);

        diagnostics.Should().ContainSingle().Which.Id.Should().Be("ET0013");
    }

    [Fact(DisplayName = "ET0013: Common code outside features, such as the endpoint plumbing, may build HTTP results")]
    public async Task ResultsOutsideFeatures_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await Analyze("""
            public static class Plumbing
            {
                public static Microsoft.AspNetCore.Http.IResult Gone() => Microsoft.AspNetCore.Http.TypedResults.NoContent();
            }
            """);

        diagnostics.Should().BeEmpty();
    }

    private static Task<ImmutableArray<Diagnostic>> Analyze(string source) => ConsumerCompilation.Analyze(Usings + source);

    private static string Handler(string body) => $$"""
        public sealed record Request;

        public sealed class Handler : IRequestHandler<Request, Outcome<string, TodoErrors.NotFound>>
        {
            public Task<Outcome<string, TodoErrors.NotFound>> HandleAsync(Request request, CancellationToken cancellationToken)
            {
                {{body}}
            }
        }
        """;

    private static string Validated(string outcome) => $$"""
        public sealed record Request(string Name) : IValidatable
        {
            public void Validate(Rules rules) => rules.Add("name", "Required.");
        }

        public sealed class Handler : IRequestHandler<Request, {{outcome}}>
        {
            public Task<{{outcome}}> HandleAsync(Request request, CancellationToken cancellationToken) =>
                Task.FromResult<{{outcome}}>("");
        }
        """;
}
