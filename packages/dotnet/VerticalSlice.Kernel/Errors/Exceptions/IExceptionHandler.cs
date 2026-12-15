namespace VerticalSlice.Kernel;

/// <summary>Answers a request that failed with an unexpected exception.</summary>
/// <typeparam name="TException">The exact exception type to handle, not its derived types.</typeparam>
/// <remarks>Prefer an <see cref="ErrorAdapterAttribute"/> member, which turns the exception into an error the handler lists.</remarks>
public interface IExceptionHandler<in TException> where TException : Exception
{
    /// <summary>Logs the exception and returns the response to send.</summary>
    /// <param name="exception">The exception that was thrown. Don't expose its message.</param>
    /// <returns>The response, usually from an error's <c>ToProblem()</c>.</returns>
    ValueTask<IResult> HandleAsync(TException exception);
}
