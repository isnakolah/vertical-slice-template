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

    public T Value { get; }

    /// <summary>True once a rule in this chain has failed: later rules skip themselves.</summary>
    public bool HasFailed { get; }

    /// <summary>The field's name in messages, such as "First name", or "Tags item 3" in a collection.</summary>
    public string Label => PathNames.Label(_label, _path, _index);

    /// <summary>The rules being written: for rules that compare against <see cref="Rules.Now"/>.</summary>
    public Rules Rules => _rules;

    /// <summary>Records a failure and stops the chain. The message is "{Label} {requirement}." unless <paramref name="message"/> replaces it.</summary>
    public Field<T> Fail(string requirement, string? message = null)
    {
        _rules.Fail(_path, _index, message ?? $"{Label} {requirement}.");

        return new Field<T>(_rules, Value, _path, _label, _index, hasFailed: true);
    }

    /// <summary>Fails with <paramref name="requirement"/> unless <paramref name="passes"/>. Pass a constant requirement here; build interpolated ones only on failure, through <see cref="Fail"/>.</summary>
    public Field<T> Check(bool passes, string requirement, string? message = null) =>
        HasFailed || passes ? this : Fail(requirement, message);

    /// <summary>A one-off rule: <c>.Must(Quantity % PackSize == 0, "must be a multiple of the pack size")</c>.</summary>
    public Field<T> Must(bool condition, string requirement, string? message = null) =>
        Check(condition, requirement, message);

    /// <summary>
    /// For policies, where the user fixes everything at once: reports every requirement that fails, as one
    /// message each, then stops the chain.
    /// </summary>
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
