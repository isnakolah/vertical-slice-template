namespace VerticalSlice.Kernel;

/// <summary>
/// Marks a <c>partial record struct</c> as text with rules: the generator writes it as a wrapper over a trimmed
/// <see cref="string"/> that can only hold a value meeting them, with JSON conversion and an implicit conversion to
/// <see cref="string"/>.
/// </summary>
/// <remarks>
/// The rules live in the type, so a signature that takes one states its precondition, and code past the request's
/// binding never sees a value that breaks it.
/// </remarks>
/// <example>
/// <code>
/// [Text(MaxLength = TodoLimits.TitleMaxLength, Blank = Blank.Refused)]
/// public readonly partial record struct TodoTitle;
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class TextAttribute : Attribute
{
    /// <summary>Gets the maximum number of characters after trimming, inclusive.</summary>
    public int MaxLength { get; init; } = int.MaxValue;

    /// <summary>Gets what text that is empty or only whitespace means.</summary>
    public Blank Blank { get; init; } = Blank.Refused;
}

/// <summary>Specifies what text that is empty or only whitespace means for a <see cref="TextAttribute"/> type.</summary>
public enum Blank
{
    /// <summary>Blank text is refused, as <c>NotEmpty()</c> refuses it.</summary>
    Refused,

    /// <summary>Blank text is kept as the empty string.</summary>
    Allowed,
}

/// <summary>
/// Marks a <c>partial record struct</c> as a whole number with a range: the generator writes it as a wrapper over a
/// <see cref="long"/> that can only hold a value in the range, with JSON conversion and an implicit conversion to
/// <see cref="long"/>.
/// </summary>
/// <example>
/// <code>
/// [Number(Min = 1, Max = ExpenseLimits.LineMaxCents)]
/// public readonly partial record struct LineAmount;
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class NumberAttribute : Attribute
{
    /// <summary>Gets the smallest value allowed, inclusive.</summary>
    public long Min { get; init; } = long.MinValue;

    /// <summary>Gets the largest value allowed, inclusive.</summary>
    public long Max { get; init; } = long.MaxValue;
}

/// <summary>Defines a <see cref="TextAttribute"/> type, which the generator implements for it.</summary>
/// <typeparam name="TSelf">The type itself.</typeparam>
/// <remarks>Lets code that handles every such type, such as the database's value converters, read and build one.</remarks>
public interface IRefinedText<TSelf> where TSelf : struct, IRefinedText<TSelf>
{
    /// <summary>Gets the text, trimmed.</summary>
    string Value { get; }

    /// <summary>Returns whether text meets the type's rules, and if so, the text trimmed.</summary>
    /// <param name="text">The text to check.</param>
    /// <param name="value">The value when the text meets the rules; otherwise, the default.</param>
    static abstract bool TryFrom(string? text, out TSelf value);
}

/// <summary>Defines a <see cref="NumberAttribute"/> type, which the generator implements for it.</summary>
/// <typeparam name="TSelf">The type itself.</typeparam>
/// <remarks>Lets code that handles every such type, such as the database's value converters, read and build one.</remarks>
public interface IRefinedNumber<TSelf> where TSelf : struct, IRefinedNumber<TSelf>
{
    /// <summary>Gets the number.</summary>
    long Value { get; }

    /// <summary>Returns whether a number is in the type's range, and if so, the value.</summary>
    /// <param name="number">The number to check.</param>
    /// <param name="value">The value when the number is in range; otherwise, the default.</param>
    static abstract bool TryFrom(long number, out TSelf value);
}
