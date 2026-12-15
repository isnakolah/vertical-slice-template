namespace VerticalSlice.Kernel;

/// <summary>
/// Builds a failed <c>Outcome&lt;...&gt;</c> from an error where the type is only known generically, as in a pipeline
/// step's <c>TResponse</c>. An outcome is a union with one case per error, so the error's own case is used. A type that
/// isn't an outcome doesn't compile.
/// </summary>
public static class OutcomeFailure
{
    /// <summary>
    /// The outcome holding <paramref name="error"/>, when <typeparamref name="TResponse"/> lists the error's type;
    /// otherwise false.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="response">When this method returns <see langword="true"/>, the failed outcome.</param>
    public static bool TryCreate<TResponse>(Error error, out TResponse response)
        where TResponse : IOutcomeFactory<TResponse>
    {
        ArgumentNullException.ThrowIfNull(error);

        return TResponse.TryFromError(error, out response);
    }
}
