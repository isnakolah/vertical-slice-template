using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using HashidsNet;

namespace VerticalSlice.Kernel;

/// <summary>An ID that's a number in the database and short text, such as <c>k5Yq2wLmR8x</c>, everywhere else.</summary>
/// <param name="Value">The number the database stores; zero or less means no ID.</param>
/// <remarks>Use the entity's own type, declared with <see cref="StrongIdAttribute"/>, which wraps this one.</remarks>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
[JsonConverter(typeof(IdJsonConverter))]
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
public readonly record struct Id(int Value) : IStronglyTypedId
{
    /// <summary>The environment variable that holds the salt. Changing it changes every ID clients have.</summary>
    public const string HashidsSaltEnvironmentVariableName = "HASHIDS_SALT";
    private const int MinimumHashLength = 11;
    private static readonly IHashids Hashids = CreateHashids();

    /// <inheritdoc/>
    public bool HasValue => Value > 0;

    /// <inheritdoc/>
    public override string ToString()
    {
        return HasValue
            ? Hashids.Encode(Value)
            : string.Empty;
    }

    /// <summary>The ID for a database number; no ID when it's zero or less.</summary>
    public static implicit operator Id(int value)
    {
        return value > 0
            ? new Id(value)
            : default;
    }

    /// <summary>The ID as clients see it, empty when there's none.</summary>
    public static implicit operator string(Id id)
    {
        return id.ToString();
    }
    
    /// <summary>The number the database stores.</summary>
    public static implicit operator int(Id id)
    {
        return id.Value;
    }

    /// <summary>The ID for a client's text, or one with no value if the text isn't valid.</summary>
    public static implicit operator Id(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return default;

        // Hashids decodes some strings that it would never produce (other casings, extra characters, several numbers),
        // so one ID could have many spellings. Only the encoding of exactly one positive number is accepted.
        int[] decoded = Hashids.Decode(hash);

        return decoded is [> 0 and int value] && Hashids.Encode(value) == hash
            ? new Id(value)
            : default;
    }

    /// <summary>Tries to convert a client's text to an ID.</summary>
    /// <param name="str">The text to convert. It's case-sensitive.</param>
    /// <param name="id">When this method returns, the ID, or one with no value if the conversion failed.</param>
    public static bool TryParse(string? str, out Id id)
    {
        id = (Id)str;
    
        return id.HasValue;
    }

    private static IHashids CreateHashids()
    {
        string? salt = Environment.GetEnvironmentVariable(HashidsSaltEnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(salt))
        {
            throw new InvalidOperationException(
                $"Environment variable '{HashidsSaltEnvironmentVariableName}' must be set to encode and decode strong IDs.");
        }

        return new Hashids(salt, MinimumHashLength);
    }
}

/// <summary>Reads and writes an ID in JSON as its text. Text that isn't an ID is read as one with no value.</summary>
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
public class IdJsonConverter : JsonConverter<Id>
{
    public override Id Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Unexpected token parsing ID. Expected String, got {reader.TokenType}.");

        string value = reader.GetString() ?? string.Empty;

        return value;
    }

    public override void Write(Utf8JsonWriter writer, Id value, JsonSerializerOptions options)
    {
        // Serialize the raw value (if you need to keep it secret in output, consider writing value.ToString() instead).
        writer.WriteStringValue(value);
    }
}
