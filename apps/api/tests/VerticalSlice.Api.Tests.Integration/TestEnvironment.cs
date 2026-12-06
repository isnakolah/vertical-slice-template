using System.Runtime.CompilerServices;

namespace VerticalSlice.Api.Tests.Integration;

internal static class TestEnvironment
{
    /// <summary>
    /// The ID encoder reads its salt once per process, and a failed read is final. Set before any test runs, so a test
    /// that uses an ID doesn't depend on another having started the web host, which loads a developer's .env, first.
    /// </summary>
    [ModuleInitializer]
    internal static void SetIdSalt()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Id.HashidsSaltEnvironmentVariableName)))
            Environment.SetEnvironmentVariable(Id.HashidsSaltEnvironmentVariableName, "integration-tests");
    }
}
