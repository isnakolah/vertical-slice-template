using System.Runtime.CompilerServices;
using VerifyTests;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Where Verify keeps a test's approved snapshot, and what it hides from one. A snapshot is the whole output a test
/// pins down, committed as <c>Snapshots/{Class}.{Test}.verified.*</c> beside the test file. A run that produces
/// something else writes a <c>.received.*</c> file next to it and fails. To accept a change, review the diff and
/// replace the verified file with the received one. Received files are gitignored.
/// </summary>
internal static class SnapshotSettings
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        Verifier.DerivePathInfo((sourceFile, _, type, method) => new PathInfo(
            directory: Path.Combine(Path.GetDirectoryName(sourceFile)!, "Snapshots"),
            typeName: type.Name,
            methodName: method.Name));

        // A problem's traceId is the request's Request-Id, new on every request.
        VerifierSettings.ScrubMember("traceId");
    }
}
