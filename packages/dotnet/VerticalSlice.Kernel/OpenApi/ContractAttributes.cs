namespace VerticalSlice.Kernel;

/// <summary>
/// The value the OpenAPI examples show for a member, such as <c>[Example("Ship the first feature")]</c>. Only needed
/// for what <see cref="ContractExamples"/> can't tell from the member's name and type; a test names any it misses.
/// Without a value, the member is left out of examples.
/// </summary>
/// <param name="value">The example value, or null to leave the member out.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ExampleAttribute(object? value = null) : Attribute
{
    /// <summary>The value to show, or null to leave the member out.</summary>
    public object? Value { get; } = value;
}

/// <summary>
/// The enum a string member's values come from, such as an organization's status. The document lists its names, and
/// says more can be added, so a client handles one it doesn't know.
/// </summary>
/// <param name="enumType">The enum type, such as <c>typeof(OrganizationStatus)</c>.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ValuesOfAttribute(Type enumType) : Attribute
{
    /// <summary>What the document adds to such a member's description.</summary>
    public const string ExtensibleNote = "More values can be added: treat one you don't know as you would a missing one.";

    /// <summary>The enum the member's values come from.</summary>
    public Type EnumType { get; } = enumType;

    /// <summary>The enum's names, without <c>Unknown</c>, which stands for "none of these" in code and is never sent.</summary>
    /// <param name="enumType">The enum to list. Any other type throws.</param>
    public static string[] NamesOf(Type enumType) =>
        Enum.GetNames(enumType).Where(name => name != "Unknown").ToArray();
}
