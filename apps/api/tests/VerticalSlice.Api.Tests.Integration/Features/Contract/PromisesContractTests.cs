using VerticalSlice.Api.Tests.Integration.PromiseChecking;

namespace VerticalSlice.Api.Tests.Integration.Features.Contract;

/// <summary>
/// Keeps each request's promise snapshot (<c>Features/Contract/Promises/&lt;Request&gt;.txt</c>) in step with what it
/// promises. The snapshots are the reviewable record: a change to who may send a request, or to what it does, shows up
/// there as a changed line. Outside CI a new promise is added to its snapshot here; see <see cref="PromiseSnapshots"/>
/// and <c>docs/adr/0010-promises.md</c>.
/// </summary>
public sealed class PromisesContractTests
{
    private static readonly (string Request, string[] Lines)[] Declared =
        [.. RequestPromisesTests.RequestTypes.Select(type => (type.Name, RequestPromiseChecker.Describe(type).ToArray()))];

    [Fact(DisplayName = "Promises: every request promise is in the request's snapshot")]
    public void Every_request_promise_is_listed()
    {
        string[] missing =
        [
            .. Declared
                .SelectMany(request => PromiseSnapshots.Record(request.Request, request.Lines).Select(line => $"{request.Request}: {line}"))
                .Order(StringComparer.Ordinal),
        ];

        missing.Should().BeEmpty(
            "each request's snapshot in Features/Contract/Promises lists its promises, so a change to one shows in review. " +
            "Run the tests outside CI to add these lines, and commit them:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, missing)}{Environment.NewLine}");
    }

    [Fact(DisplayName = "Promises: every promise in a request's snapshot is still made")]
    public void Every_listed_request_promise_is_made() =>
        Declared
            .SelectMany(request => PromiseSnapshots.For(request.Request).Except(request.Lines).Select(line => $"{request.Request}: {line}"))
            .Should().BeEmpty(
                "a request no longer makes a promise it made: who may send it, or what it does, changed. That needs a " +
                "person's approval; once given, remove the line from its snapshot");

    [Fact(DisplayName = "Promises: every snapshot belongs to a type that makes promises")]
    public void Every_snapshot_has_its_type()
    {
        HashSet<string> known =
        [
            .. Declared.Select(request => request.Request),
            .. EntityPromisesTests.Checked.Select(entity => entity.Name),
        ];

        PromiseSnapshots.Types().Where(type => !known.Contains(type)).Should().BeEmpty(
            "no request or entity with these names makes promises any more. For a rename, rename the snapshot too; " +
            "removing one drops what its type promised, which needs a person's approval");
    }
}
