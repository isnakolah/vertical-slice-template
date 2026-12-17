using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// Keeps <c>promises.txt</c> in step with what each request promises. The file is the reviewable record: a change to who
/// may send a request, or to what it does, shows up there as a changed line. See <c>docs/adr/0010-promises.md</c>.
/// </summary>
public sealed class PromisesContractTests
{
    private static readonly (string Request, string[] Lines)[] Declared =
        [.. RequestPromisesTests.RequestTypes.Select(type => (type.Name, RequestPromiseChecker.Describe(type).ToArray()))];

    [Fact(DisplayName = "Promises: every request promise is listed in promises.txt")]
    public void Every_request_promise_is_listed()
    {
        string[] missing =
        [
            .. Declared
                .SelectMany(request => request.Lines.Except(PromisesFile.For(request.Request)).Select(line => $"{request.Request} | {line}"))
                .Order(StringComparer.Ordinal),
        ];

        missing.Should().BeEmpty(
            "promises.txt lists every request promise, so a change to one shows in review. Add these lines, keeping the file sorted:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, missing)}{Environment.NewLine}");
    }

    [Fact(DisplayName = "Promises: every request promise in promises.txt is still made")]
    public void Every_listed_request_promise_is_made() =>
        Declared
            .SelectMany(request => PromisesFile.For(request.Request).Except(request.Lines).Select(line => $"{request.Request} | {line}"))
            .Should().BeEmpty(
                "a request no longer makes a promise it made: who may send it, or what it does, changed. That needs a " +
                "human's approval; once given, remove the line");
}
