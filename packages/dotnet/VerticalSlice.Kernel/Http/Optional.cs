using System.Text.Json;
using System.Text.Json.Serialization;

namespace VerticalSlice.Kernel;

/// <summary>A member of a JSON Merge Patch body (RFC 7396) that may be absent.</summary>
/// <typeparam name="T">The member's type; nullable if clients may clear it.</typeparam>
/// <remarks>
/// It tells a member that wasn't sent (<see cref="IsSet"/> is false) from one sent as <c>null</c>, which clears the field.
/// </remarks>
[JsonConverter(typeof(OptionalJsonConverterFactory))]
public readonly record struct Optional<T>
{
    private readonly T _value;

    /// <summary>Initializes a member that was sent.</summary>
    /// <param name="value">The value sent, which can be null.</param>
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
    /// <param name="current">The field's current value.</param>
    public T Or(T current) => IsSet ? _value : current;

    /// <summary>Wraps a value as one that was sent.</summary>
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
