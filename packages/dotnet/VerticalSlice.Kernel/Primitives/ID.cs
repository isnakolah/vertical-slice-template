using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using HashidsNet;

namespace VerticalSlice.Kernel;

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
[JsonConverter(typeof(IdJsonConverter))]
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
public readonly record struct Id(int Value) : IStronglyTypedId
{
    public const string HashidsSaltEnvironmentVariableName = "HASHIDS_SALT";
    private const int MinimumHashLength = 11;
    private static readonly IHashids Hashids = CreateHashids();

    public bool HasValue => Value > 0;

    public override string ToString()
    {
        return HasValue
            ? Hashids.Encode(Value)
            : string.Empty;
    }

    public static implicit operator Id(int value)
    {
        return value > 0
            ? new Id(value)
            : default;
    }

    public static implicit operator string(Id id)
    {
        return id.ToString();
    }
    
    public static implicit operator int(Id id)
    {
        return id.Value;
    }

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
