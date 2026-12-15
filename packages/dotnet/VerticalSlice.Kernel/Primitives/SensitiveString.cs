using System.Text.Json;
using System.Text.Json.Serialization;

namespace VerticalSlice.Kernel;

/// <summary>Text that's masked when printed or logged, such as a password or a token.</summary>
/// <remarks>It isn't encrypted, and JSON contains the real text.</remarks>
[JsonConverter(typeof(SensitiveStringJsonConverter))]
public readonly record struct SensitiveString
{
    /// <summary>Gets the real text.</summary>
    public string Value { get; }

    private readonly string _maskedValue;

    private bool HasValue { get; init; }

    private SensitiveString(string value)
    {
        Value = value;
        HasValue = !string.IsNullOrEmpty(value);
        _maskedValue = HasValue ? MaskValue(value) : string.Empty;
    }

    public override string ToString() => _maskedValue;

    /// <summary>Wraps text as sensitive.</summary>
    public static implicit operator SensitiveString(string value) => new(value);

    /// <summary>Returns the real text, not the mask.</summary>
    public static implicit operator string(SensitiveString sensitive) => sensitive.Value;

    /// <summary>Wraps text, and returns whether there was any.</summary>
    /// <param name="str">The text to wrap.</param>
    /// <param name="sensitive">When this method returns, the wrapped text.</param>
    public static bool TryParse(string str, out SensitiveString sensitive)
    {
        sensitive = new SensitiveString(str);
        return sensitive.HasValue;
    }

    private static string MaskValue(string input) => new('#', 10);
}

/// <summary>Reads and writes a <see cref="SensitiveString"/> in JSON as its real text, not the mask.</summary>
public class SensitiveStringJsonConverter : JsonConverter<SensitiveString>
{
    public override SensitiveString Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Unexpected token parsing SensitiveString. Expected String, got {reader.TokenType}.");

        string value = reader.GetString() ?? string.Empty;

        return value;
    }

    public override void Write(Utf8JsonWriter writer, SensitiveString value, JsonSerializerOptions options)
    {
        // Serialize the raw value (if you need to keep it secret in output, consider writing value.ToString() instead).
        writer.WriteStringValue(value.Value);
    }
}