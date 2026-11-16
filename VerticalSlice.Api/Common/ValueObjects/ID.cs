using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using HashidsNet;

namespace VerticalSlice.Api;

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
[JsonConverter(typeof(IDJsonConverter))]
[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
public readonly record struct ID(int Value) : IStronglyTypedId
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

    public static implicit operator ID(int value)
    {
        return value > 0
            ? new ID(value)
            : default;
    }

    public static implicit operator string(ID id)
    {
        return id.ToString();
    }
    
    public static implicit operator int(ID id)
    {
        return id.Value;
    }

    public static implicit operator ID(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
            return default;
            
        var decoded = Hashids.Decode(hash);
        var value = decoded.FirstOrDefault();

        return value > 0
            ? new ID(value)
            : default;
    }

    public static bool TryParse(string? str, out ID id)
    {
        id = (ID)str;
    
        return id.HasValue;
    }

    private static IHashids CreateHashids()
    {
        var salt = Environment.GetEnvironmentVariable(HashidsSaltEnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(salt))
        {
            throw new InvalidOperationException(
                $"Environment variable '{HashidsSaltEnvironmentVariableName}' must be set to encode and decode strong IDs.");
        }

        return new Hashids(salt, MinimumHashLength);
    }
}

[SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
public class IDJsonConverter : JsonConverter<ID>
{
    public override ID Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Unexpected token parsing ID. Expected String, got {reader.TokenType}.");

        var value = reader.GetString() ?? string.Empty;

        return value;
    }

    public override void Write(Utf8JsonWriter writer, ID value, JsonSerializerOptions options)
    {
        // Serialize the raw value (if you need to keep it secret in output, consider writing value.ToString() instead).
        writer.WriteStringValue(value);
    }
}
