using System.Text.Json;
using System.Text.Json.Serialization;

namespace VerticalSlice.Kernel;

/// <summary>
/// A member of a JSON Merge Patch body (RFC 7396) that may be absent. System.Text.Json can't otherwise tell a member
/// that wasn't sent from one sent as <c>null</c>: absent leaves <see cref="IsSet"/> false (leave the field as it is),
/// while a value, <c>null</c> included, sets it (<c>null</c> clears a nullable field).
/// </summary>
[JsonConverter(typeof(OptionalJsonConverterFactory))]
public readonly record struct Optional<T>
{
    private readonly T _value;

    public Optional(T value)
    {
        _value = value;
        IsSet = true;
    }

    /// <summary>Whether the member was in the body.</summary>
    public bool IsSet { get; }

    /// <summary>The value sent; only meaningful when <see cref="IsSet"/>.</summary>
    public T Value => _value;

    /// <summary>The value sent, or <paramref name="current"/> when the member was absent.</summary>
    public T Or(T current) => IsSet ? _value : current;

    public static implicit operator Optional<T>(T value) => new(value);

    public override string ToString() => IsSet ? _value?.ToString() ?? "null" : "(unset)";
}

/// <summary>Reads and writes <see cref="Optional{T}"/> as the bare value it wraps.</summary>
public sealed class OptionalJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(Optional<>);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(OptionalJsonConverter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;

    private sealed class OptionalJsonConverter<T> : JsonConverter<Optional<T>>
    {
        // Called for null tokens too, so an explicit null is a set value rather than an absent one.
        public override bool HandleNull => true;

        public override Optional<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(JsonSerializer.Deserialize<T>(ref reader, options)!);

        public override void Write(Utf8JsonWriter writer, Optional<T> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.Value, options);
    }
}
