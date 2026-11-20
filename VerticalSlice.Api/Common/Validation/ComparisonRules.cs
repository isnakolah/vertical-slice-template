using System.Runtime.CompilerServices;

namespace VerticalSlice.Api;

/// <summary>
/// Rules that compare a value with a limit or another field. The other side reads by name when it's a field
/// or <c>rules.Today</c> ("End date must be after start date."), by value otherwise ("must be greater than 0").
/// A null value passes: add <c>Required()</c> to make it required.
/// </summary>
public static class ComparisonRules
{
    public static Field<T> GreaterThan<T>(this Field<T> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

    public static Field<T> GreaterThanOrEqual<T>(this Field<T> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(limit) >= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or more", message);

    public static Field<T> LessThan<T>(this Field<T> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

    public static Field<T> LessThanOrEqual<T>(this Field<T> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(limit) <= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or less", message);

    public static Field<T> Between<T>(this Field<T> field, T min, T max, string? message = null) where T : IComparable<T> =>
        field.HasFailed || (field.Value.CompareTo(min) >= 0 && field.Value.CompareTo(max) <= 0)
            ? field
            : field.Fail($"must be between {PathNames.Describe("", min)} and {PathNames.Describe("", max)}", message);

    /// <summary>For dates and times: <c>rules.For(EndDate).After(StartDate)</c>, <c>rules.For(DueDate).After(rules.Today)</c>.</summary>
    public static Field<T> After<T>(this Field<T> field, T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

    public static Field<T> Before<T>(this Field<T> field, T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : IComparable<T> =>
        field.HasFailed || field.Value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);

    /// <summary>The same as another field: <c>rules.For(ConfirmPassword).Equal(Password)</c>. Messages never include either value.</summary>
    public static Field<T> Equal<T>(this Field<T> field, T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
        field.HasFailed || EqualityComparer<T>.Default.Equals(field.Value, other)
            ? field
            : field.Fail($"must match {PathNames.Describe(otherName, "the expected value")}", message);

    // For nullable fields, such as an optional end date: skipped when there's no value.

    public static Field<T?> GreaterThan<T>(this Field<T?> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : struct, IComparable<T> =>
        field.HasFailed || field.Value is not { } value || value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

    public static Field<T?> LessThan<T>(this Field<T?> field, T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") where T : struct, IComparable<T> =>
        field.HasFailed || field.Value is not { } value || value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

    public static Field<T?> After<T>(this Field<T?> field, T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : struct, IComparable<T> =>
        field.HasFailed || field.Value is not { } value || value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

    public static Field<T?> Before<T>(this Field<T?> field, T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : struct, IComparable<T> =>
        field.HasFailed || field.Value is not { } value || value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);

    /// <summary>Compared only when both have a value: <c>rules.For(EndDate).After(StartDate)</c> with both optional.</summary>
    public static Field<T?> After<T>(this Field<T?> field, T? other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : struct, IComparable<T> =>
        other is { } limit ? field.After(limit, message, otherName) : field;

    public static Field<T?> Before<T>(this Field<T?> field, T? other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") where T : struct, IComparable<T> =>
        other is { } limit ? field.Before(limit, message, otherName) : field;
}

/// <summary>Rules for values that are either there or not: optional structs, IDs, enums.</summary>
public static class PresenceRules
{
    /// <summary>For an optional value that a condition makes required: <c>if (IsCompany) rules.For(CompanyId).Required();</c></summary>
    public static Field<T?> Required<T>(this Field<T?> field, string? message = null) where T : struct =>
        field.Check(field.Value.HasValue, "is required", message);

    /// <inheritdoc cref="Required{T}(Field{T?}, string?)"/>
    public static Field<T> Required<T>(this Field<T> field, string? message = null) where T : class? =>
        field.Check(field.Value is not null, "is required", message);

    /// <summary>A strongly-typed ID that has a value.</summary>
    public static Field<T> NotEmpty<T>(this Field<T> field, string? message = null) where T : struct, IStronglyTypedId =>
        field.Check(field.Value.HasValue, "must not be empty", message);

    public static Field<T?> NotEmpty<T>(this Field<T?> field, string? message = null) where T : struct, IStronglyTypedId =>
        field.Check(field.Value is { HasValue: true }, "must not be empty", message);

    public static Field<Guid> NotEmpty(this Field<Guid> field, string? message = null) =>
        field.Check(field.Value != Guid.Empty, "must not be empty", message);

    /// <summary>One of the enum's named values: JSON can carry any number into an enum.</summary>
    public static Field<TEnum> IsInEnum<TEnum>(this Field<TEnum> field, string? message = null) where TEnum : struct, Enum =>
        field.Check(Enum.IsDefined(field.Value), "must be one of the allowed values", message);

    public static Field<TEnum?> IsInEnum<TEnum>(this Field<TEnum?> field, string? message = null) where TEnum : struct, Enum =>
        field.Check(field.Value is not { } value || Enum.IsDefined(value), "must be one of the allowed values", message);
}

/// <summary>Rules for a collection as a whole. For rules on each item, use <c>rules.ForEach</c>.</summary>
public static class CollectionRules
{
    public static Field<TCollection> NotEmpty<TCollection>(this Field<TCollection> field, string? message = null) where TCollection : System.Collections.IEnumerable? =>
        field.Check(Count(field.Value, stopAt: 1) > 0, "must not be empty", message);

    public static Field<TCollection> MaxCount<TCollection>(this Field<TCollection> field, int max, string? message = null) where TCollection : System.Collections.IEnumerable? =>
        field.HasFailed || Count(field.Value, stopAt: max + 1) <= max ? field : field.Fail($"must have {max} items or fewer", message);

    public static Field<TCollection> MinCount<TCollection>(this Field<TCollection> field, int min, string? message = null) where TCollection : System.Collections.IEnumerable? =>
        field.HasFailed || field.Value is null || Count(field.Value, stopAt: min) >= min ? field : field.Fail($"must have at least {min} items", message);

    // Counts without enumerating when the collection knows its size, and stops early when it doesn't.
    private static int Count(System.Collections.IEnumerable? items, int stopAt)
    {
        switch (items)
        {
            case null:
                return 0;

            case System.Collections.ICollection collection:
                return collection.Count;

            default:
                var count = 0;
                var enumerator = items.GetEnumerator();

                try
                {
                    while (count < stopAt && enumerator.MoveNext())
                        count++;
                }
                finally
                {
                    (enumerator as IDisposable)?.Dispose();
                }

                return count;
        }
    }
}
