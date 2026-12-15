using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VerticalSlice.Kernel;

/// <summary>Declares the sorts a list offers by naming members of the view model it returns.</summary>
/// <remarks>
/// Clients send the member's JSON name, and the list is ordered by the column the member is mapped from. A declaration
/// that can't work (a member with no mapping, one that can be null, no default) throws when it's first read.
/// </remarks>
/// <example>
/// <code>
/// public static SortKeys&lt;Todo&gt; Sorts { get; } = SortKeys.From(TodoViewModel.Projection)
///     .AddDefaultDescending(todo => todo.CreatedAt)
///     .Add(todo => todo.Title);
/// </code>
/// </example>
public static class SortKeys
{
    /// <summary>Starts a list's sorts. Add each one after it, and one default.</summary>
    /// <param name="projection">The view model's generated projection, such as <c>TodoViewModel.Projection</c>.</param>
    public static SortKeys<TRow, TView> From<TRow, TView>(Expression<Func<TRow, TView>> projection) =>
        new SortKeys<TRow, TView>(projection);
}

/// <summary>The sorts a list offers: their fields, their columns and the default.</summary>
/// <remarks>Validation, paging and the OpenAPI document all read <see cref="IPagedRequest{TSelf, TRow}.Sorts"/>.</remarks>
public abstract class SortKeys<TRow> : ISortKeys
{
    private readonly Dictionary<string, SortKey<TRow>> _columns = new Dictionary<string, SortKey<TRow>>(StringComparer.Ordinal);
    private readonly List<string> _fields = [];
    private string? _defaultSort;

    private protected SortKeys()
    {
    }

    /// <summary>The sort used when the client sends none, such as <c>-createdAt</c>.</summary>
    public string DefaultSort => _defaultSort
        ?? throw new InvalidOperationException($"The sorts of {typeof(TRow).Name} have no default. Declare one with AddDefault or AddDefaultDescending.");

    /// <summary>The fields a client may sort by, in the order they were declared.</summary>
    public IReadOnlyList<string> Fields => _fields;

    /// <summary>The column <paramref name="field"/> orders by. Only call it with one of <see cref="Fields"/>.</summary>
    /// <param name="field">The field to look up, without a leading <c>-</c>.</param>
    public SortKey<TRow> ColumnFor(string field) => _columns[field];

    private protected void AddColumn<TKey>(string field, Expression<Func<TRow, TKey>> column)
    {
        // The next page starts after the last row's value, and nothing comes after null in SQL: rows would be skipped.
        if (Nullable.GetUnderlyingType(typeof(TKey)) is not null)
            throw new ArgumentException($"A list can't be sorted by '{field}': its column can be null, and paging would skip rows.");

        _columns.Add(field, new SortKey<TRow, TKey>(column));
        _fields.Add(field);
    }

    private protected void SetDefaultSort(string sort)
    {
        if (_defaultSort is not null)
            throw new InvalidOperationException($"The sorts of {typeof(TRow).Name} have two defaults, '{_defaultSort}' and '{sort}'. Keep one.");

        _defaultSort = sort;
    }
}

/// <summary>The sorts of a list that returns <typeparamref name="TView"/>. Start one with <see cref="SortKeys.From"/>.</summary>
public sealed class SortKeys<TRow, TView> : SortKeys<TRow>
{
    private readonly ParameterExpression _row;
    private readonly Dictionary<string, Expression> _columnsByMember;

    internal SortKeys(Expression<Func<TRow, TView>> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);

        if (projection.Body is not MemberInitExpression view)
            throw new ArgumentException($"The projection must be 'row => new {typeof(TView).Name} {{ ... }}', as the generated one is.", nameof(projection));

        _row = projection.Parameters[0];
        _columnsByMember = view.Bindings.OfType<MemberAssignment>().ToDictionary(assignment => assignment.Member.Name, assignment => assignment.Expression);
    }

    /// <summary>Offers a sort by <paramref name="member"/>, in either direction. Ties are broken by the row's ID.</summary>
    /// <param name="member">The view model's member, such as <c>todo => todo.Title</c>.</param>
    /// <remarks>The member can't be nullable, because paging would skip rows, and should have an indexed column.</remarks>
    public SortKeys<TRow, TView> Add<TKey>(Expression<Func<TView, TKey>> member)
    {
        AddMember(member);

        return this;
    }

    /// <summary>As <see cref="Add{TKey}(Expression{Func{TView, TKey}})"/>, and sorts by it, lowest first, when the client sends no sort.</summary>
    /// <param name="member">The view model's member, such as <c>member => member.CreatedAt</c>.</param>
    public SortKeys<TRow, TView> AddDefault<TKey>(Expression<Func<TView, TKey>> member)
    {
        SetDefaultSort(AddMember(member));

        return this;
    }

    /// <summary>As <see cref="Add{TKey}(Expression{Func{TView, TKey}})"/>, and sorts by it, highest or newest first, when the client sends no sort.</summary>
    /// <param name="member">The view model's member, such as <c>todo => todo.CreatedAt</c>.</param>
    public SortKeys<TRow, TView> AddDefaultDescending<TKey>(Expression<Func<TView, TKey>> member)
    {
        SetDefaultSort("-" + AddMember(member));

        return this;
    }

    /// <summary>Offers a sort by a column the response doesn't show.</summary>
    /// <param name="field">The name clients send in <c>sort</c>, in camelCase.</param>
    /// <param name="column">The entity's column to order by, which can't be nullable.</param>
    /// <remarks>Prefer <see cref="Add{TKey}(Expression{Func{TView, TKey}})"/>: nothing checks this name against the response.</remarks>
    public SortKeys<TRow, TView> Add<TKey>(string field, Expression<Func<TRow, TKey>> column)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentNullException.ThrowIfNull(column);

        AddColumn(field, column);

        return this;
    }

    private string AddMember<TKey>(Expression<Func<TView, TKey>> member)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (member.Body is not MemberExpression { Expression: ParameterExpression, Member: PropertyInfo property })
            throw new ArgumentException($"'{member}' must name a member of {typeof(TView).Name}, such as 'view => view.Title'.", nameof(member));

        if (property.IsDefined(typeof(JsonIgnoreAttribute)))
            throw new ArgumentException($"{typeof(TView).Name}.{property.Name} isn't in the response, so clients don't know it by that name.", nameof(member));

        // A nullable string is only marked so on the property: its type is the same.
        if (new NullabilityInfoContext().Create(property).ReadState == NullabilityState.Nullable)
            throw new ArgumentException($"A list can't be sorted by {typeof(TView).Name}.{property.Name}: it can be null, and paging would skip rows.", nameof(member));

        if (!_columnsByMember.TryGetValue(property.Name, out Expression? column))
            throw new ArgumentException($"{typeof(TView).Name}.{property.Name} has no column: its mapping doesn't set it.", nameof(member));

        string field = JsonNamingPolicy.CamelCase.ConvertName(property.Name);

        AddColumn(field, Expression.Lambda<Func<TRow, TKey>>(column, _row));

        return field;
    }
}

/// <summary>A list's sorts seen without the row type: the fields and the default. Read by the OpenAPI document.</summary>
public interface ISortKeys
{
    /// <summary>The sort used when the client sends none, such as <c>-createdAt</c>.</summary>
    string DefaultSort { get; }

    /// <summary>The fields a client may sort by, in the order they were declared.</summary>
    IReadOnlyList<string> Fields { get; }
}

/// <summary>One sort field's column, whose type is available through <see cref="ApplyColumnTo{TResult}"/>.</summary>
public abstract class SortKey<TRow>
{
    /// <summary>Passes the column, with its real type, to a handler and returns the handler's result.</summary>
    /// <param name="handler">The handler to call.</param>
    public abstract TResult ApplyColumnTo<TResult>(ISortColumnHandler<TRow, TResult> handler);
}

/// <summary>Code that orders by a sort field's column, whatever the column's type.</summary>
public interface ISortColumnHandler<TRow, out TResult>
{
    /// <summary>Handles the column the client asked to sort by.</summary>
    /// <param name="column">The entity's column, such as <c>todo => todo.CreatedAt</c>.</param>
    /// <typeparam name="TKey">The column's type, such as <see cref="DateTime"/>.</typeparam>
    TResult HandleColumn<TKey>(Expression<Func<TRow, TKey>> column);
}

internal sealed class SortKey<TRow, TKey>(Expression<Func<TRow, TKey>> column) : SortKey<TRow>
{
    public override TResult ApplyColumnTo<TResult>(ISortColumnHandler<TRow, TResult> handler) => handler.HandleColumn(column);
}
