namespace VerticalSlice.Kernel;

/// <summary>Failures of the server itself, with nothing about the cause in what the client sees.</summary>
public static class ServerErrors
{
    /// <summary>
    /// Anything thrown that nothing turned into a value: a bug, or a dependency failing in a way no adapter knows.
    /// Sent by the exception handlers, so even a fault answers in the same shape as every other error, and in place of
    /// any other <see cref="UnexpectedError"/>: a client can do the same about each, so it sees one code for all.
    /// </summary>
    public sealed record Unexpected()
        : UnexpectedError("server.error", "Something went wrong on the server")
    {
        public override string Detail => "The request couldn't be completed. Try again later; if it keeps happening, report it with this response's traceId.";
    }
}
