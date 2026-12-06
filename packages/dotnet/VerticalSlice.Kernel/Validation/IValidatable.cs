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
    void Validate(Rules rules);
}
