using System.Collections;
using System.Runtime.CompilerServices;

namespace VerticalSlice.Kernel;

/// <summary>
/// Rules that compare a value with a limit or another field. The other side reads by name when it's a field
/// or <c>rules.Today</c> ("End date must be after start date."), by value otherwise ("must be greater than 0").
/// A null value passes: add <c>Required()</c> to make it required.
/// </summary>
public static class ComparisonRules
{
    extension<T>(Field<T> field)
        where T : IComparable<T>
    {
        public Field<T> GreaterThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

        public Field<T> GreaterThanOrEqual(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) >= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or more", message);

        public Field<T> LessThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

        public Field<T> LessThanOrEqual(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) <= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or less", message);

        public Field<T> Between(T min, T max, string? message = null) =>
            field.HasFailed || (field.Value.CompareTo(min) >= 0 && field.Value.CompareTo(max) <= 0)
                ? field
                : field.Fail($"must be between {PathNames.Describe("", min)} and {PathNames.Describe("", max)}", message);

        /// <summary>For dates and times: <c>rules.For(EndDate).After(StartDate)</c>, <c>rules.For(DueDate).After(rules.Today)</c>.</summary>
        public Field<T> After(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

        public Field<T> Before(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);
    }

    extension<T>(Field<T> field)
    {
        /// <summary>The same as another field: <c>rules.For(ConfirmPassword).Equal(Password)</c>. Messages never include either value.</summary>
        public Field<T> Equal(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || EqualityComparer<T>.Default.Equals(field.Value, other)
                ? field
                : field.Fail($"must match {PathNames.Describe(otherName, "the expected value")}", message);
    }

    extension<T>(Field<T?> field)
        where T : struct, IComparable<T>
    {
        // For nullable fields, such as an optional end date: skipped when there's no value.

        public Field<T?> GreaterThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

        public Field<T?> LessThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

        public Field<T?> After(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

        public Field<T?> Before(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);

        /// <summary>Compared only when both have a value: <c>rules.For(EndDate).After(StartDate)</c> with both optional.</summary>
        public Field<T?> After(T? other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            other is { } limit ? field.After(limit, message, otherName) : field;

        public Field<T?> Before(T? other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            other is { } limit ? field.Before(limit, message, otherName) : field;
    }
}

/// <summary>Rules for values that are either there or not: optional structs, IDs, enums.</summary>
public static class PresenceRules
{
    extension<T>(Field<T?> field)
        where T : struct
    {
        /// <summary>For an optional value that a condition makes required: <c>if (IsCompany) rules.For(CompanyId).Required();</c></summary>
        public Field<T?> Required(string? message = null) =>
            field.Check(field.Value.HasValue, "is required", message);
    }

    extension<T>(Field<T> field)
        where T : class?
    {
        /// <inheritdoc cref="Required{T}(Field{T?}, string?)"/>
        public Field<T> Required(string? message = null) =>
            field.Check(field.Value is not null, "is required", message);
    }

    extension<T>(Field<T> field)
        where T : struct, IStronglyTypedId
    {
        /// <summary>A strongly-typed ID that has a value.</summary>
        public Field<T> NotEmpty(string? message = null) =>
            field.Check(field.Value.HasValue, "must not be empty", message);
    }

    extension<T>(Field<T?> field)
        where T : struct, IStronglyTypedId
    {
        public Field<T?> NotEmpty(string? message = null) =>
            field.Check(field.Value is { HasValue: true }, "must not be empty", message);
    }

    extension(Field<Guid> field)
    {
        public Field<Guid> NotEmpty(string? message = null) =>
            field.Check(field.Value != Guid.Empty, "must not be empty", message);
    }

    extension<TEnum>(Field<TEnum> field)
        where TEnum : struct, Enum
    {
        /// <summary>One of the enum's named values: JSON can carry any number into an enum.</summary>
        public Field<TEnum> IsInEnum(string? message = null) =>
            field.Check(Enum.IsDefined(field.Value), "must be one of the allowed values", message);
    }

    extension<TEnum>(Field<TEnum?> field)
        where TEnum : struct, Enum
    {
        public Field<TEnum?> IsInEnum(string? message = null) =>
            field.Check(field.Value is not { } value || Enum.IsDefined(value), "must be one of the allowed values", message);
    }
}

/// <summary>Rules for a collection as a whole. For rules on each item, use <c>rules.ForEach</c>.</summary>
public static class CollectionRules
{
    extension<TCollection>(Field<TCollection> field)
        where TCollection : System.Collections.IEnumerable?
    {
        public Field<TCollection> NotEmpty(string? message = null) =>
            field.Check(Count(field.Value, stopAt: 1) > 0, "must not be empty", message);

        public Field<TCollection> MaxCount(int max, string? message = null) =>
            field.HasFailed || Count(field.Value, stopAt: max + 1) <= max ? field : field.Fail($"must have {max} items or fewer", message);

        public Field<TCollection> MinCount(int min, string? message = null) =>
            field.HasFailed || field.Value is null || Count(field.Value, stopAt: min) >= min ? field : field.Fail($"must have at least {min} items", message);
    }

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
                int count = 0;
                IEnumerator enumerator = items.GetEnumerator();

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
