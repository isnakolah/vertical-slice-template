using System.Reflection;
using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// Every request's promises (<see cref="IHasRequestPromises{TRequest}"/>), checked through the real API: each request
/// is sent by someone not signed in, an organization's admin, a member, the admin of another organization and a system
/// admin, about generated entities, with generated bodies. See <see cref="RequestPromiseChecker{TRequest}"/>.
/// </summary>
public sealed class RequestPromisesTests
{
    // Each one is sent by all five callers, each in a world of their own. PROMISE_ITERATIONS runs more, to look harder.
    private static readonly long Iterations = long.TryParse(Environment.GetEnvironmentVariable("PROMISE_ITERATIONS"), out long iterations) ? iterations : 12;

    /// <summary>Gets every routed request in the API: each type with a command or query attribute.</summary>
    internal static Type[] RequestTypes { get; } = typeof(Program).Assembly.GetTypes()
        .Where(type => type.GetCustomAttribute<CommandAttribute>() is not null || type.GetCustomAttribute<QueryAttribute>() is not null)
        .OrderBy(type => type.Name, StringComparer.Ordinal)
        .ToArray();

    public static TheoryData<string> Requests => [.. RequestTypes.Select(type => type.Name)];

    [Fact(DisplayName = "Promises: every request says who may send it and what it does")]
    public void Every_request_declares_its_promises() =>
        RequestTypes.Where(type => !type.GetInterfaces().Any(IsRequestPromises)).Select(type => type.Name).Should().BeEmpty(
            "each request implements IHasRequestPromises<itself>, saying who can see what it's about, who may send it and " +
            "what it does (see Common/Promises/RequestPromises.cs and the Todo requests for examples)");

    [Theory(DisplayName = "Promises: a request answers each caller as its promises say")]
    [MemberData(nameof(Requests))]
    public async Task Request_keeps_its_promises(string request)
    {
        Type type = RequestTypes.Single(candidate => candidate.Name == request);
        using PromiseHost host = new();
        RequestPromiseReport report = await RequestPromiseChecker.RunAsync(type, host, Iterations);

        report.Answers.Should().Contain(
            RequestPromiseChecker.Describe(type).Last().StartsWith("refuses", StringComparison.Ordinal) ? "refused" : "succeeded",
            "a promise no generated case reaches proves nothing: the generators in PromiseChecking/ need to make the inputs it covers");
    }

    private static bool IsRequestPromises(Type contract) =>
        contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IHasRequestPromises<>);
}
