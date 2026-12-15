namespace VerticalSlice.Kernel;

/// <summary>
/// One value being checked. Each rule returns a copy, and once a rule fails the rest of the chain is
/// skipped, so a field reports one error: <c>NotEmpty().MaxLength(50)</c> never says both.
/// </summary>
/// <remarks>
/// Writing a rule: return the field untouched when it passes, and call <see cref="Fail"/> only when it
/// doesn't, so that a message (often interpolated) is only built for failures:
/// <code>
/// public static Field&lt;string?&gt; MaxLength(this Field&lt;string?&gt; field, int max, string? message = null) =>
///     field.HasFailed || field.Value is null || field.Value.Length &lt;= max
///         ? field
///         : field.Fail($"must be {max} characters or fewer", message);
/// </code>
/// A requirement reads as the end of a sentence: the label goes in front, giving "Title must be ...".
/// </remarks>
public readonly struct Field<T>
{
    private readonly Rules _rules;
    private readonly string _path;
    private readonly string? _label;
    private readonly int _index;

    internal Field(Rules rules, T value, string path, string? label, int index, bool hasFailed = false)
    {
        _rules = rules;
        Value = value;
        _path = path;
        _label = label;
        _index = index;
        HasFailed = hasFailed;
    }

    /// <summary>Gets the value being checked.</summary>
    public T Value { get; }

    /// <summary>True once a rule in this chain has failed: later rules skip themselves.</summary>
    public bool HasFailed { get; }

    /// <summary>The field's name in messages, such as "First name", or "Tags item 3" in a collection.</summary>
    public string Label => PathNames.Label(_label, _path, _index);

    /// <summary>The rules being written: for rules that compare against <see cref="Rules.Now"/>.</summary>
    public Rules Rules => _rules;

    /// <summary>Records a failure and skips the rest of the chain.</summary>
    /// <param name="requirement">What the value must be, such as <c>"must be 50 characters or fewer"</c>.</param>
    /// <param name="message">The full message to use instead of "{Label} {requirement}.".</param>
    /// <remarks>Never include the value in the text: it could be a password.</remarks>
    public Field<T> Fail(string requirement, string? message = null)
    {
        _rules.Fail(_path, _index, message ?? $"{Label} {requirement}.");

        return new Field<T>(_rules, Value, _path, _label, _index, hasFailed: true);
    }

    /// <summary>Records a failure if the value is invalid.</summary>
    /// <param name="passes"><see langword="true"/> if the value is valid; otherwise, <see langword="false"/>.</param>
    /// <param name="requirement">What the value must be, such as <c>"must be a valid email address"</c>.</param>
    /// <param name="message">The full message to use instead of "{Label} {requirement}.".</param>
    /// <remarks>
    /// For writing named rules; in a <c>Validate</c> method, use <see cref="Must"/>. If the requirement is interpolated, use
    /// <see cref="Fail"/> so it's only built on failure.
    /// </remarks>
    public Field<T> Check(bool passes, string requirement, string? message = null) =>
        HasFailed || passes ? this : Fail(requirement, message);

    /// <summary>Requires a custom condition to be met.</summary>
    /// <param name="condition"><see langword="true"/> if the value is valid; otherwise, <see langword="false"/>.</param>
    /// <param name="message">The error message after the field's label, such as <c>"must be a multiple of the pack size"</c>.</param>
    /// <remarks>
    /// The condition is evaluated even if an earlier rule in the chain failed, so the value can still be null. To write the
    /// whole sentence, use <see cref="Rules.Add"/>.
    /// </remarks>
    /// <example>
    /// <code>
    /// rules.For(Quantity).Must(
    ///     condition: Quantity % PackSize == 0,
    ///     message: "must be a multiple of the pack size");
    ///
    /// // "quantity": ["Quantity must be a multiple of the pack size."]
    /// </code>
    /// </example>
    public Field<T> Must(bool condition, string message) =>
        Check(condition, requirement: message);

    /// <summary>Checks several requirements and reports every one that fails, as <see cref="Policies.Password"/> does.</summary>
    /// <param name="requirements">The checks, such as <c>(hasDigit, "must contain a number")</c>.</param>
    public Field<T> CheckAll(params ReadOnlySpan<(bool Passes, string Requirement)> requirements)
    {
        if (HasFailed)
            return this;

        bool failed = false;

        foreach ((bool passes, string? requirement) in requirements)
        {
            if (passes)
                continue;

            _rules.Fail(_path, _index, $"{Label} {requirement}.");
            failed = true;
        }

        return failed ? new Field<T>(_rules, Value, _path, _label, _index, hasFailed: true) : this;
    }
}
