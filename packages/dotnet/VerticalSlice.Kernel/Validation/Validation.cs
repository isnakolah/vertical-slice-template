namespace VerticalSlice.Kernel;

/// <summary>
/// Validates any object, in or out of a request: <c>Validation.Check(dto)</c>. Runs the validator generated for
/// its type (null checks, nested objects, then its own <see cref="IValidatable.Validate"/>), so the result is the
/// same as the 400 an endpoint would send.
/// </summary>
public static class Validation
{
    /// <summary>Checks <paramref name="value"/> against its rules and returns every failure: none when it's valid.</summary>
    /// <param name="value">The request, DTO or message to check. A type with no rules is always valid.</param>
    /// <param name="utcNow">The time rules compare against. Defaults to now: pass a fixed time in tests.</param>
    public static ValidationErrors Check<T>(T value, DateTime? utcNow = null) where T : class
    {
        Rules rules = new Rules(utcNow);

        Run(value, rules);

        return rules.Errors;
    }

    /// <summary>Whether <typeparamref name="T"/> has any rules: a generated validator, or its own <see cref="IValidatable.Validate"/>.</summary>
    public static bool HasRules<T>() => Generated<T>.Validate is not null || typeof(IValidatable).IsAssignableFrom(typeof(T));

    internal static void Run<T>(T value, Rules rules) where T : class
    {
        if (Generated<T>.Validate is { } validate)
            validate(value, rules);
        else if (value is IValidatable validatable)
            validatable.Validate(rules);
    }

    /// <summary>Called by the generated validators when the assembly loads.</summary>
    /// <remarks>Called by the generated validators (Validators.g.cs in each app), not by hand.</remarks>
    /// <param name="validate">The type's generated validator. It replaces one registered before.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register<T>(Action<T, Rules> validate) => Generated<T>.Validate = validate;

    /// <summary>Calls a type's own rules without boxing a struct. Used by generated validators.</summary>
    /// <remarks>Called by the generated validators (Validators.g.cs in each app), not by hand.</remarks>
    /// <param name="value">The object whose <see cref="IValidatable.Validate"/> to run.</param>
    /// <param name="rules">Where its failures go.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Own<T>(T value, Rules rules) where T : IValidatable => value.Validate(rules);

    // One static field per type: finding a type's validator costs a field read, not a dictionary lookup.
    private static class Generated<T>
    {
        public static Action<T, Rules>? Validate;
    }
}
