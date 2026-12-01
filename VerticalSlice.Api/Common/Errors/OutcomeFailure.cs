using System.Collections.Concurrent;
using System.Reflection;

namespace VerticalSlice.Api;

/// <summary>
/// Builds a failed <c>Outcome&lt;...&gt;</c> from an error where the type is only known generically, as in a pipeline
/// step's <c>TResponse</c>. An outcome is a union with one constructor per case, so the error's own case is used.
/// </summary>
public static class OutcomeFailure
{
    private static readonly ConcurrentDictionary<(Type Outcome, Type Error), ConstructorInfo?> Constructors = new();

    /// <summary>
    /// The outcome holding <paramref name="error"/>, when <typeparamref name="TResponse"/> is an outcome that lists the
    /// error's type; otherwise false.
    /// </summary>
    public static bool TryCreate<TResponse>(Error error, out TResponse response)
    {
        ArgumentNullException.ThrowIfNull(error);

        ConstructorInfo? constructor = Constructors.GetOrAdd((typeof(TResponse), error.GetType()), static key =>
            key.Outcome.IsAssignableTo(typeof(IOutcome))
                ? key.Outcome.GetConstructors().FirstOrDefault(c => c.GetParameters() is [{ } only] && only.ParameterType == key.Error)
                : null);

        response = constructor is null ? default! : (TResponse)constructor.Invoke([error]);

        return constructor is not null;
    }
}
