using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using VerticalSlice.Api.Common.Persistence.Migrations;

namespace VerticalSlice.Api;

/// <summary>Specifies what a <c>Sets</c> statement says about a field of the row it promises.</summary>
public enum PromisedFieldKind
{
    /// <summary>Part of the row's unique key: it picks out which row is meant.</summary>
    Key,

    /// <summary>Set to what the factory makes it.</summary>
    Set,

    /// <summary>Left as it was on a row that's already there, since the factory doesn't set it.</summary>
    Kept,
}

/// <summary>A field of the row a <c>Sets</c> statement promises, and where its value comes from.</summary>
/// <param name="Property">The field, such as <c>FeatureOverride.IsEnabled</c>.</param>
/// <param name="Kind">Whether it picks out the row, is set, or is kept.</param>
/// <param name="Source">
/// The value as its line prints it: the input it's taken from, such as <c>request.State.Enabled</c>, or a constant, such
/// as <c>User</c>; <see langword="null"/> for a kept field, or a key field the factory leaves empty.
/// </param>
public sealed record PromisedField(PropertyInfo Property, PromisedFieldKind Kind, string? Source);

/// <summary>The row a <c>Sets</c> statement promises: the factory that makes it, and what that says about each field.</summary>
/// <remarks>
/// <see cref="Trace"/> runs the factory on made-up inputs, changing one input at a time, to find which input each field is
/// taken from. The lines then show the row field by field, so a change to the factory's body changes them too.
/// </remarks>
public sealed class PromisedRow
{
    private static readonly HashSet<string> Audit =
        ["Id", "Version", "CreatedOn", "CreatedById", "LastUpdatedOn", "LastUpdatedById", "DeletedOn", "DeletedById", "IsDeleted"];

    private static readonly DateTime Epoch = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Delegate _factory;

    private PromisedRow(Type row, Delegate factory, IReadOnlyList<PromisedField> fields)
    {
        Row = row;
        _factory = factory;
        Fields = fields;
    }

    /// <summary>Gets the entity the row is, such as <c>FeatureOverride</c>.</summary>
    public Type Row { get; }

    /// <summary>Gets each field the row has, besides its ID and audit fields, in the order the entity declares them.</summary>
    public IReadOnlyList<PromisedField> Fields { get; }

    /// <summary>Gets the fields of the row's unique key.</summary>
    public IEnumerable<PromisedField> Key => Fields.Where(promised => promised.Kind == PromisedFieldKind.Key);

    /// <summary>Returns the row the factory makes for a subject and a request.</summary>
    /// <param name="subject">The entity the request's route names.</param>
    /// <param name="request">The request.</param>
    public object Make(object subject, object request)
    {
        try
        {
            return _factory.DynamicInvoke(subject, request)!;
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            throw error.InnerException;
        }
    }

    /// <summary>Returns what a factory says about each field of the row it makes.</summary>
    /// <param name="subject">The entity the request's route names, such as <c>ApplicationUser</c>.</param>
    /// <param name="request">The request.</param>
    /// <param name="row">The entity the factory makes, such as <c>FeatureOverride</c>.</param>
    /// <param name="factory">The factory: <c>Func&lt;TSubject, TRequest, TRow&gt;</c>.</param>
    /// <param name="factoryText">The factory's code, such as <c>(user, request) => FeatureOverride.ForUser(...)</c>, for the names of its inputs.</param>
    /// <exception cref="InvalidOperationException">The row has no unique key, so nothing says which row is meant.</exception>
    public static PromisedRow Trace(Type subject, Type request, Type row, Delegate factory, string factoryText)
    {
        HashSet<string> key = UniqueKeyOf(row);

        if (key.Count == 0)
            throw new InvalidOperationException($"{row.Name} has no unique index, so Sets can't say which row it means. Give it one in its configuration.");

        Match names = Regex.Match(factoryText, @"^\s*\(\s*(\w+)\s*,\s*(\w+)\s*\)\s*=>");
        string subjectName = names.Success ? names.Groups[1].Value : "subject";
        string requestName = names.Success ? names.Groups[2].Value : "request";

        Inputs baseline = new(changed: null);
        object baseRow = Run(baseline);

        Dictionary<PropertyInfo, List<(string Path, object? Was, object? Now, object? Changed)>> dependsOn = [];
        PropertyInfo[] fields = FieldsOf(row);

        foreach ((string path, object? was) in baseline.Leaves)
        {
            Inputs variant = new(changed: path);
            object changedRow = Run(variant);

            foreach (PropertyInfo field in fields)
            {
                if (!Equals(field.GetValue(baseRow), field.GetValue(changedRow)))
                {
                    if (!dependsOn.TryGetValue(field, out var sources))
                        dependsOn[field] = sources = [];

                    sources.Add((path, was, variant.Leaves[path], field.GetValue(changedRow)));
                }
            }
        }

        List<PromisedField> promised = [];

        foreach (PropertyInfo field in fields)
        {
            object? value = field.GetValue(baseRow);
            bool isKey = key.Contains(field.Name);

            string? source = dependsOn.TryGetValue(field, out var sources)
                ? sources is [var only] && Equals(value, only.Was) && Equals(only.Changed, only.Now)
                    ? only.Path
                    : $"from {string.Join(" and ", sources.Select(one => one.Path))}"
                : value is null ? null : Literal(value);

            PromisedFieldKind kind = isKey ? PromisedFieldKind.Key : source is null ? PromisedFieldKind.Kept : PromisedFieldKind.Set;
            promised.Add(new PromisedField(field, kind, source));
        }

        return new PromisedRow(row, factory, promised);

        object Run(Inputs inputs)
        {
            object madeSubject = inputs.Make(subject, subjectName, entity: true)!;
            object madeRequest = inputs.Make(request, requestName, entity: false)!;
            return new PromisedRow(row, factory, []).Make(madeSubject, madeRequest);
        }
    }

    /// <summary>Returns the statement's lines, as the request's promise snapshot shows them.</summary>
    /// <remarks>
    /// One line names the row by its key, one says what it's set to, and one what it keeps. Each reads on its own, since
    /// a snapshot sorts its lines.
    /// </remarks>
    public IEnumerable<string> Describe()
    {
        string noun = RequestPromises<object>.Noun(Row);
        string[] key = [.. Key.Where(field => field.Source is not null).Select(Shown)];
        string[] set = [.. Fields.Where(field => field.Kind == PromisedFieldKind.Set).Select(Shown)];
        string[] kept = [.. Fields.Where(field => field.Kind == PromisedFieldKind.Kept).Select(field => Words(field.Property))];

        yield return $"sets exactly one {noun}, for {string.Join(", ", key)}";

        if (set.Length > 0)
            yield return $"sets the {noun} to {string.Join(", ", set)}";

        if (kept.Length > 0)
            yield return $"sets the {noun}, keeping its {Joined(kept)}";
    }

    /// <summary>Returns a field's name in words, such as <c>"enabled"</c> for <c>IsEnabled</c> or <c>"organization"</c> for <c>OrganizationId</c>.</summary>
    /// <param name="property">The field.</param>
    public static string Words(PropertyInfo property)
    {
        string name = property.Name;
        Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

        if (type == typeof(bool) && name.Length > 2 && name.StartsWith("Is", StringComparison.Ordinal) && char.IsUpper(name[2]))
            name = name[2..];

        foreach (string suffix in new[] { "Utc", "Id" })
        {
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
                name = name[..^suffix.Length];
        }

        return string.Concat(name.Select((letter, index) => char.IsUpper(letter) && index > 0 ? $" {char.ToLowerInvariant(letter)}" : $"{char.ToLowerInvariant(letter)}"));
    }

    private static string Shown(PromisedField field) => $"{Words(field.Property)}: {field.Source}";

    private static string Joined(string[] words) => words.Length == 1 ? words[0] : $"{string.Join(", ", words[..^1])} and {words[^1]}";

    private static string Literal(object value) => value switch
    {
        bool flag => flag ? "true" : "false",
        string text => $"\"{text}\"",
        DateTime time => time.ToString("O"),
        _ => value.ToString()!,
    };

    // The fields of every unique index besides the primary key, as the database the app is built for has them: one
    // index on some databases, one for each kind of row on others.
    private static HashSet<string> UniqueKeyOf(Type row) =>
    [
        .. new ApplicationDbContextModelSnapshot().Model.FindEntityType(row.FullName!)?.GetIndexes()
               .Where(index => index.IsUnique)
               .SelectMany(index => index.Properties.Select(property => property.Name))
           ?? [],
    ];

    private static PropertyInfo[] FieldsOf(Type row) =>
    [
        .. row.GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetIndexParameters().Length == 0
                               && property.SetMethod is not null
                               && (property.PropertyType.IsValueType || property.PropertyType == typeof(string))
                               && !Audit.Contains(property.Name)),
    ];

    // Made-up inputs: each value a different one, and the one at the changed path different again.
    private sealed class Inputs(string? changed)
    {
        public Dictionary<string, object?> Leaves { get; } = [];

        public object? Make(Type type, string path, bool entity)
        {
            if (Leaf(type, path) is (true, var value))
                return value;

            if (!entity && (type.IsInterface || type.IsAbstract || type.IsArray || type.GetConstructors().Length == 0))
                return null;

            object made;

            if (entity || type.GetConstructor(Type.EmptyTypes) is not null)
            {
                made = entity ? RuntimeHelpers.GetUninitializedObject(type) : Activator.CreateInstance(type)!;

                foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (property.GetIndexParameters().Length > 0 || property.GetSetMethod(nonPublic: true) is not { } setter)
                        continue;

                    if (entity && Leaf(property.PropertyType, $"{path}.{property.Name}") is (true, var leaf))
                        setter.Invoke(made, [leaf]);
                    else if (!entity)
                        setter.Invoke(made, [Make(property.PropertyType, $"{path}.{property.Name}", entity: false)]);
                }

                return made;
            }

            ConstructorInfo constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
            ParameterInfo[] parameters = constructor.GetParameters();

            return constructor.Invoke([.. parameters.Select(parameter => Make(parameter.ParameterType, $"{path}.{Pascal(parameter.Name!)}", entity: false))]);
        }

        private (bool IsLeaf, object? Value) Leaf(Type declared, string path)
        {
            Type type = Nullable.GetUnderlyingType(declared) ?? declared;
            int index = Leaves.Count + 1;
            int variant = path == changed ? 1 : 0;
            int number = 100 + (index * 2) + variant;

            object? value =
                type == typeof(bool) ? variant == 1
                : type == typeof(string) ? $"{path}#{variant}"
                : type == typeof(int) ? number
                : type == typeof(long) ? (long)number
                : type == typeof(decimal) ? (decimal)number
                : type == typeof(double) ? (double)number
                : type == typeof(Guid) ? new Guid(number, 0, 0, new byte[8])
                : type == typeof(DateTime) ? Epoch.AddDays(number)
                : type.IsEnum ? Enum.GetValues(type).GetValue(variant % Enum.GetValues(type).Length)
                : type.GetMethods(BindingFlags.Public | BindingFlags.Static).FirstOrDefault(method =>
                      method.Name == "op_Implicit" && method.ReturnType == type && method.GetParameters() is [{ ParameterType: var from }] && from == typeof(int))
                  is { } fromNumber ? fromNumber.Invoke(null, [number])
                : null;

            if (value is null)
                return (false, null);

            Leaves.TryAdd(path, value);
            return (true, value);
        }

        private static string Pascal(string name) => $"{char.ToUpperInvariant(name[0])}{name[1..]}";
    }
}
