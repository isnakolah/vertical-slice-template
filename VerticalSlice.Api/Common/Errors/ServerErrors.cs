namespace VerticalSlice.Api;

/// <summary>Failures of the server itself, with nothing about the cause in what the client sees.</summary>
public static class ServerErrors
{
    /// <summary>
    /// Anything thrown that nothing turned into a value: a bug, or a dependency failing in a way no adapter knows.
    /// Sent by the exception handlers, so even a fault answers in the same shape as every other error.
    /// </summary>
    public sealed record Unexpected()
        : UnexpectedError("server.unexpected", "An unexpected error occurred.");
}
