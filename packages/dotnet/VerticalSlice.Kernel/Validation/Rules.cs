using System.Runtime.CompilerServices;

namespace VerticalSlice.Kernel;

/// <summary>
/// What <see cref="IValidatable.Validate"/> writes its rules against. Start a rule with <c>For</c>, chain
/// checks onto it, and read <see cref="Errors"/> afterwards.
/// </summary>
/// <remarks>
/// Validating a valid object allocates nothing beyond this instance: <see cref="Field{T}"/> is a struct, field
/// names come from the compiler (<see cref="CallerArgumentExpressionAttribute"/>), and error keys, labels and
/// messages are only worked out when a rule fails. Nested objects share this instance, under a path prefix.
/// </remarks>
public sealed class Rules
{
    private Dictionary<string, List<string>>? _errors;
    private (string Path, int Index)[] _scopes = [];
    private int _depth;
    private string? _bodyMember;

    /// <param name="utcNow">The time rules compare against: IDateTimeService.UtcNow in the app, a fixed time in tests. Defaults to now.</param>
    public Rules(DateTime? utcNow = null) => Now = utcNow ?? DateTime.UtcNow;

    /// <summary>The time rules compare against, in UTC.</summary>
    public DateTime Now { get; }

    /// <summary>Today's date, in UTC.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Now);

    public bool IsValid => _errors is null;

    /// <summary>The failures so far, keyed by the field's JSON path, such as <c>todo.title</c>.</summary>
    public ValidationErrors Errors =>
        _errors is null
            ? ValidationErrors.None
            : new ValidationErrors(_errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));

    /// <summary>Starts the rules for one value. Its name in errors and messages comes from the expression you pass.</summary>
    /// <param name="label">The name messages use, when the property name doesn't read well: "Email address".</param>
    public Field<T> For<T>(T value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value, path, label, -1);

    /// <inheritdoc cref="For{T}"/>
    public Field<string?> For(string? value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value, path, label, -1);

    /// <summary>Starts the rules for a <see cref="SensitiveString"/>'s text, so the string rules apply. Messages never include the value.</summary>
    public Field<string?> For(SensitiveString value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value.Value, path, label, -1);

    /// <summary>Applies <paramref name="rules"/> to every item, each reported on its own: <c>tags[2]</c>.</summary>
    public void ForEach<T>(IEnumerable<T>? items, Action<Field<T>> rules, string? label = null, [CallerArgumentExpression(nameof(items))] string path = "")
    {
        switch (items)
        {
            case null:
                return;

            case IReadOnlyList<T> list:
                for (int i = 0; i < list.Count; i++)
                    rules(new Field<T>(this, list[i], path, label, i));
                return;

            default:
                int index = 0;
                foreach (T? item in items)
                    rules(new Field<T>(this, item, path, label, index++));
                return;
        }
    }

    /// <inheritdoc cref="ForEach{T}"/>
    public void ForEach(IEnumerable<string?>? items, Action<Field<string?>> rules, string? label = null, [CallerArgumentExpression(nameof(items))] string path = "") =>
        ForEach<string?>(items, rules, label, path);

    /// <summary>
    /// Runs a nested object's rules, generated null checks included, with its fields reported under its
    /// path: <c>address.city</c>. Only needed in hand-written code: generated validators already do this
    /// for every member whose type is validated.
    /// </summary>
    public void Validate<T>(T? nested, [CallerArgumentExpression(nameof(nested))] string path = "") where T : class
    {
        if (nested is null)
            return;

        using (Under(path))
            Validation.Run(nested, this);
    }

    /// <summary>Records a failure directly, for a rule that isn't about one field. <paramref name="path"/> is the C# name, such as <c>nameof(Email)</c>.</summary>
    public void Add(string path, string message) => Fail(path, -1, message);

    /// <summary>Reports the fields of a nested object under <paramref name="path"/> until disposed. Used by generated validators.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Scope Under(string path, int index = -1)
    {
        if (_depth == _scopes.Length)
            Array.Resize(ref _scopes, Math.Max(4, _depth * 2));

        _scopes[_depth++] = (path, index);

        return new Scope(this);
    }

    /// <summary>
    /// While a request's own rules run: its <c>[FromBody]</c> member is the JSON body itself, so
    /// <c>rules.For(User.Password)</c> is reported as <c>password</c>, as the client sent it. Used by generated validators.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public BodyScope Body(string member)
    {
        string? previous = _bodyMember;
        _bodyMember = member;

        return new BodyScope(this, previous);
    }

    /// <summary>A failure of a member that is null but mustn't be: "Title is required.".</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public void Required(string path, string? label = null) =>
        Fail(path, -1, $"{label ?? PathNames.Label(null, path, -1)} is required.");

    internal void Fail(string path, int index, string message)
    {
        string key = KeyOf(path, index);
        Dictionary<string, List<string>> errors = _errors ??= new Dictionary<string, List<string>>(StringComparer.Ordinal);

        if (!errors.TryGetValue(key, out List<string>? messages))
            errors[key] = messages = [];

        messages.Add(message);
    }

    private string KeyOf(string path, int index)
    {
        string key = PathNames.Key(path, index, _depth == 0 ? _bodyMember : null);

        for (int i = _depth - 1; i >= 0; i--)
        {
            string scope = PathNames.Key(_scopes[i].Path, _scopes[i].Index, i == 0 ? _bodyMember : null);

            key = scope.Length == 0 ? key : key.Length == 0 ? scope : $"{scope}.{key}";
        }

        return key;
    }

    /// <summary>Ends a <see cref="Under"/>. A struct, so <c>using</c> it allocates nothing.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public readonly struct Scope(Rules rules) : IDisposable
    {
        public void Dispose() => rules._depth--;
    }

    /// <summary>Ends a <see cref="Body"/>.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public readonly struct BodyScope(Rules rules, string? previous) : IDisposable
    {
        public void Dispose() => rules._bodyMember = previous;
    }
}

/// <summary>Validation failures, keyed by the field's JSON path.</summary>
public sealed class ValidationErrors
{
    public static readonly ValidationErrors None = new(new Dictionary<string, string[]>());

    public ValidationErrors(IReadOnlyDictionary<string, string[]> byField) => ByField = byField;

    /// <summary>Messages per field, such as <c>"todo.title": ["Title must not be empty."]</c>.</summary>
    public IReadOnlyDictionary<string, string[]> ByField { get; }

    public bool IsValid => ByField.Count == 0;

    /// <summary>
    /// A problem's <c>detail</c> for these fields: <c>2 fields are invalid. Correct them and resend the request.</c>
    /// </summary>
    /// <param name="problem">What's wrong with each, such as <c>invalid</c> or <c>already in use</c>.</param>
    /// <param name="fix">What to do about it, such as <c>Correct</c> or <c>Change</c>.</param>
    public string Summary(string problem, string fix) =>
        ByField.Count == 1
            ? $"1 field is {problem}. {fix} it and resend the request."
            : $"{ByField.Count} fields are {problem}. {fix} them and resend the request.";

    /// <summary>For one field's errors in a response, such as a handler's 409.</summary>
    public static ValidationErrors For(string key, string message) => new(new Dictionary<string, string[]> { [key] = [message] });

    public override string ToString() =>
        string.Join("; ", ByField.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}"));
}
