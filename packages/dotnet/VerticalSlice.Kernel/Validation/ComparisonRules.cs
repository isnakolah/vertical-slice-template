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
        /// <summary>Above <paramref name="limit"/>, not equal to it: <c>rules.For(Quantity).GreaterThan(0)</c>.</summary>
        /// <param name="limit">The exclusive lower limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T> GreaterThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

        /// <summary><paramref name="limit"/> or more.</summary>
        /// <param name="limit">The inclusive lower limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T> GreaterThanOrEqual(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) >= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or more", message);

        /// <summary>Below <paramref name="limit"/>, not equal to it.</summary>
        /// <param name="limit">The exclusive upper limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T> LessThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

        /// <summary><paramref name="limit"/> or less.</summary>
        /// <param name="limit">The inclusive upper limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T> LessThanOrEqual(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value.CompareTo(limit) <= 0 ? field : field.Fail($"must be {PathNames.Describe(other, limit)} or less", message);

        /// <summary>From <paramref name="min"/> to <paramref name="max"/>, both included.</summary>
        /// <param name="min">The inclusive lower limit.</param>
        /// <param name="max">The inclusive upper limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<T> Between(T min, T max, string? message = null) =>
            field.HasFailed || (field.Value.CompareTo(min) >= 0 && field.Value.CompareTo(max) <= 0)
                ? field
                : field.Fail($"must be between {PathNames.Describe("", min)} and {PathNames.Describe("", max)}", message);

        /// <summary>For dates and times: <c>rules.For(EndDate).After(StartDate)</c>, <c>rules.For(DueDate).After(rules.Today)</c>.</summary>
        /// <param name="other">The date or time the value must come after, exclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T> After(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

        /// <summary>For dates and times: <c>rules.For(StartDate).Before(EndDate)</c>.</summary>
        /// <param name="other">The date or time the value must come before, exclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T> Before(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);
    }

    extension<T>(Field<T> field)
    {
        /// <summary>The same as another field: <c>rules.For(ConfirmPassword).Equal(Password)</c>. Messages never include either value.</summary>
        /// <param name="other">The value to compare with, usually another field.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T> Equal(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || EqualityComparer<T>.Default.Equals(field.Value, other)
                ? field
                : field.Fail($"must match {PathNames.Describe(otherName, "the expected value")}", message);
    }

    extension<T>(Field<T?> field)
        where T : struct, IComparable<T>
    {
        // For nullable fields, such as an optional end date: skipped when there's no value.

        /// <summary>Above <paramref name="limit"/>, not equal to it, when there's a value.</summary>
        /// <param name="limit">The exclusive lower limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T?> GreaterThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(limit) > 0 ? field : field.Fail($"must be greater than {PathNames.Describe(other, limit)}", message);

        /// <summary>Below <paramref name="limit"/>, not equal to it, when there's a value.</summary>
        /// <param name="limit">The exclusive upper limit.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="other">Filled in by the compiler with the text of <paramref name="limit"/>. Don't pass it.</param>
        public Field<T?> LessThan(T limit, string? message = null, [CallerArgumentExpression(nameof(limit))] string other = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(limit) < 0 ? field : field.Fail($"must be less than {PathNames.Describe(other, limit)}", message);

        /// <summary>For an optional date or time: after <paramref name="other"/>, when there's a value.</summary>
        /// <param name="other">The date or time the value must come after, exclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T?> After(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(other) > 0 ? field : field.Fail($"must be after {PathNames.Describe(otherName, other)}", message);

        /// <summary>For an optional date or time: before <paramref name="other"/>, when there's a value.</summary>
        /// <param name="other">The date or time the value must come before, exclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T?> Before(T other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            field.HasFailed || field.Value is not { } value || value.CompareTo(other) < 0 ? field : field.Fail($"must be before {PathNames.Describe(otherName, other)}", message);

        /// <summary>Compared only when both have a value: <c>rules.For(EndDate).After(StartDate)</c> with both optional.</summary>
        /// <param name="other">The date or time the value must come after, exclusive. Null passes.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
        public Field<T?> After(T? other, string? message = null, [CallerArgumentExpression(nameof(other))] string otherName = "") =>
            other is { } limit ? field.After(limit, message, otherName) : field;

        /// <summary>Compared only when both have a value: <c>rules.For(StartDate).Before(EndDate)</c> with both optional.</summary>
        /// <param name="other">The date or time the value must come before, exclusive. Null passes.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <param name="otherName">Filled in by the compiler with the text of <paramref name="other"/>. Don't pass it.</param>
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
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<T?> Required(string? message = null) =>
            field.Check(field.Value.HasValue, "is required", message);
    }

    extension<T>(Field<T> field)
        where T : class?
    {
        /// <summary>For an optional object that a condition makes required: <c>if (IsCompany) rules.For(Address).Required();</c></summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<T> Required(string? message = null) =>
            field.Check(field.Value is not null, "is required", message);
    }

    extension<T>(Field<T> field)
        where T : struct, IStronglyTypedId
    {
        /// <summary>A strongly-typed ID that has a value.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<T> NotEmpty(string? message = null) =>
            field.Check(field.Value.HasValue, "must not be empty", message);
    }

    extension<T>(Field<T?> field)
        where T : struct, IStronglyTypedId
    {
        /// <summary>Makes an optional strongly-typed ID required: null fails, and so does one without a value.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<T?> NotEmpty(string? message = null) =>
            field.Check(field.Value is { HasValue: true }, "must not be empty", message);
    }

    extension(Field<Guid> field)
    {
        /// <summary>A GUID other than <see cref="Guid.Empty"/>.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<Guid> NotEmpty(string? message = null) =>
            field.Check(field.Value != Guid.Empty, "must not be empty", message);
    }

    extension<TEnum>(Field<TEnum> field)
        where TEnum : struct, Enum
    {
        /// <summary>One of the enum's named values: JSON can carry any number into an enum.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<TEnum> IsInEnum(string? message = null) =>
            field.Check(Enum.IsDefined(field.Value), "must be one of the allowed values", message);
    }

    extension<TEnum>(Field<TEnum?> field)
        where TEnum : struct, Enum
    {
        /// <summary>One of the enum's named values, when there's a value: JSON can carry any number into an enum.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<TEnum?> IsInEnum(string? message = null) =>
            field.Check(field.Value is not { } value || Enum.IsDefined(value), "must be one of the allowed values", message);
    }

    extension(Field<string?> field)
    {
        /// <summary>Requires text to be the name of one of an enum's values, when there's text.</summary>
        /// <typeparam name="TEnum">The enum whose names are allowed.</typeparam>
        /// <param name="message">The full message to use instead of the default.</param>
        /// <remarks>Case-sensitive. A number fails, though <c>Enum.TryParse</c> would take it.</remarks>
        /// <example>
        /// <code>
        /// rules.For(Status).OneOf&lt;OrganizationStatus&gt;();
        ///
        /// // "status": ["Status must be one of Active, Inactive, Suspended."]
        /// </code>
        /// </example>
        public Field<string?> OneOf<TEnum>(string? message = null)
            where TEnum : struct, Enum =>
            field.HasFailed || field.Value is null || Enum.GetNames<TEnum>().Contains(field.Value)
                ? field
                : field.Fail($"must be one of {string.Join(", ", Enum.GetNames<TEnum>())}", message);
    }
}

/// <summary>Rules for a collection as a whole. For rules on each item, use <c>rules.ForEach</c>.</summary>
public static class CollectionRules
{
    extension<TCollection>(Field<TCollection> field)
        where TCollection : System.Collections.IEnumerable?
    {
        /// <summary>At least one item. A null collection fails too.</summary>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<TCollection> NotEmpty(string? message = null) =>
            field.Check(Count(field.Value, stopAt: 1) > 0, "must not be empty", message);

        /// <summary>At most <paramref name="max"/> items.</summary>
        /// <param name="max">The maximum number of items, inclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
        public Field<TCollection> MaxCount(int max, string? message = null) =>
            field.HasFailed || Count(field.Value, stopAt: max + 1) <= max ? field : field.Fail($"must have {max} items or fewer", message);

        /// <summary>At least <paramref name="min"/> items, when there's a collection.</summary>
        /// <param name="min">The minimum number of items, inclusive.</param>
        /// <param name="message">The full message to use instead of the default.</param>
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
