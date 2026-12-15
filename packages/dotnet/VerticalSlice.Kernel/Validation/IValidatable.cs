namespace VerticalSlice.Kernel;

/// <summary>
/// A request or DTO that checks its own values. Write only the rules that can't be inferred: null checks
/// for non-nullable members and validation of nested <see cref="IValidatable"/> members are generated.
/// </summary>
/// <example>
/// <code>
/// public void Validate(Rules rules)
/// {
///     rules.For(FirstName).NotEmpty().MaxLength(50);
///     rules.For(Password).Password();
///     rules.For(EndDate).After(StartDate);
/// }
/// </code>
/// </example>
public interface IValidatable
{
    /// <summary>Defines the rules the type's values must meet.</summary>
    /// <param name="rules">The rules to add to, starting with <c>rules.For(Title)</c>.</param>
    /// <remarks>Called before the handler runs. Checks that need the database or a service belong in the handler.</remarks>
    void Validate(Rules rules);
}
