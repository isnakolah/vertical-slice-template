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

    /// <summary>An empty set of rules. <see cref="Validation.Check"/> makes it for you; make one to collect errors by hand.</summary>
    /// <param name="utcNow">The time rules compare against: IDateTimeService.UtcNow in the app, a fixed time in tests. Defaults to now.</param>
    public Rules(DateTime? utcNow = null) => Now = utcNow ?? DateTime.UtcNow;

    /// <summary>The time rules compare against, in UTC.</summary>
    public DateTime Now { get; }

    /// <summary>Today's date, in UTC.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>Whether nothing has failed so far. Rules added after this can still fail.</summary>
    public bool IsValid => _errors is null;

    /// <summary>The failures so far, keyed by the field's JSON path, such as <c>todo.title</c>.</summary>
    public ValidationErrors Errors =>
        _errors is null
            ? ValidationErrors.None
            : new ValidationErrors(_errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal));

    /// <summary>Starts the rules for one member.</summary>
    /// <param name="value">The member to check, such as <c>FirstName</c>.</param>
    /// <param name="label">The name to use in messages instead of the member's, such as <c>"Website URL"</c>.</param>
    /// <param name="path">Filled in by the compiler with the text of <paramref name="value"/>. Don't pass it.</param>
    /// <remarks>Pass the member itself, not an expression: its name becomes the error key and the default label.</remarks>
    public Field<T> For<T>(T value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value, path, label, -1);

    /// <inheritdoc cref="For{T}"/>
    public Field<string?> For(string? value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value, path, label, -1);

    /// <summary>Starts the rules for a <see cref="SensitiveString"/>'s text, so the string rules apply. Messages never include the value.</summary>
    /// <param name="value">The member to check, such as <c>Password</c>.</param>
    /// <param name="label">The name to use in messages instead of the member's.</param>
    /// <param name="path">Filled in by the compiler with the text of <paramref name="value"/>. Don't pass it.</param>
    public Field<string?> For(SensitiveString value, string? label = null, [CallerArgumentExpression(nameof(value))] string path = "") =>
        new(this, value.Value, path, label, -1);

    /// <summary>Applies <paramref name="rules"/> to every item, each reported on its own: <c>tags[2]</c>.</summary>
    /// <param name="items">The collection member to check; null is skipped.</param>
    /// <param name="rules">The rules for each item, such as <c>tag => tag.NotEmpty().MaxLength(30)</c>.</param>
    /// <param name="label">The name to use in messages instead of the member's.</param>
    /// <param name="path">Filled in by the compiler with the text of <paramref name="items"/>. Don't pass it.</param>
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
    /// <param name="nested">The member to check; null is skipped.</param>
    /// <param name="path">Filled in by the compiler with the text of <paramref name="nested"/>. Don't pass it.</param>
    public void Validate<T>(T? nested, [CallerArgumentExpression(nameof(nested))] string path = "") where T : class
    {
        if (nested is null)
            return;

        using (Under(path))
            Validation.Run(nested, this);
    }

    /// <summary>Records a failure directly, such as a clash a handler finds in the database.</summary>
    /// <param name="path">The C# name of the member at fault, such as <c>nameof(Email)</c> or <c>"NewUser.Email"</c>.</param>
    /// <param name="message">The full message, such as <c>"Email is already in use."</c>.</param>
    public void Add(string path, string message) => Fail(path, -1, message);

    /// <summary>Reports the fields of a nested object under <paramref name="path"/> until disposed. Used by generated validators.</summary>
    /// <param name="path">The member holding the object, by its C# name.</param>
    /// <param name="index">The object's place in a collection, from 0; -1 when it isn't in one.</param>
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
    /// <param name="member">The <c>[FromBody]</c> member, by its C# name.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public BodyScope Body(string member)
    {
        string? previous = _bodyMember;
        _bodyMember = member;

        return new BodyScope(this, previous);
    }

    /// <summary>A failure of a member that is null but mustn't be: "Title is required.". Used by generated validators.</summary>
    /// <param name="path">The member, by its C# name.</param>
    /// <param name="label">The name the message uses, when the member's doesn't read well.</param>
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
    /// <param name="rules">The rules it was started on.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public readonly struct Scope(Rules rules) : IDisposable
    {
        /// <summary>Goes back to reporting fields under the path before. Call it once.</summary>
        public void Dispose() => rules._depth--;
    }

    /// <summary>Ends a <see cref="Body"/>.</summary>
    /// <param name="rules">The rules it was started on.</param>
    /// <param name="previous">The body member before, to go back to; null when there was none.</param>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public readonly struct BodyScope(Rules rules, string? previous) : IDisposable
    {
        /// <summary>Goes back to the body member before.</summary>
        public void Dispose() => rules._bodyMember = previous;
    }
}

/// <summary>Validation failures, keyed by the field's JSON path.</summary>
public sealed class ValidationErrors
{
    /// <summary>No failures: what a valid object gives.</summary>
    public static readonly ValidationErrors None = new(new Dictionary<string, string[]>());

    /// <summary>Initializes a new instance from existing messages. For a single field, use <see cref="For"/>.</summary>
    /// <param name="byField">The messages for each field, keyed by JSON path.</param>
    public ValidationErrors(IReadOnlyDictionary<string, string[]> byField) => ByField = byField;

    /// <summary>Messages per field, such as <c>"todo.title": ["Title must not be empty."]</c>.</summary>
    public IReadOnlyDictionary<string, string[]> ByField { get; }

    /// <summary>Whether there are no failures.</summary>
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

    /// <summary>Creates the errors for a single field.</summary>
    /// <param name="key">The field's JSON path, such as <c>name</c> or <c>newUser.email</c>.</param>
    /// <param name="message">The full message, such as <c>"A role with this name already exists."</c>.</param>
    public static ValidationErrors For(string key, string message) => new(new Dictionary<string, string[]> { [key] = [message] });

    /// <summary>Every field and its messages on one line, for logs and test failures.</summary>
    public override string ToString() =>
        string.Join("; ", ByField.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}"));
}
