using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Kernel;

/// <summary>
/// Builds the example of a request or response body from its type, so every endpoint has one and none can fall behind
/// the code. A member's value is its <see cref="ExampleAttribute"/>, or comes from its name and type. A member with
/// neither is left out, and <c>OpenApiContractTests</c> fails naming it.
/// </summary>
internal static class ContractExamples
{
    private static readonly DateTime Now = new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

    // What any feature may have. A feature's own members carry [Example].
    private static readonly Dictionary<string, object> ByName = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["FirstName"] = "Ada",
        ["LastName"] = "Lovelace",
        ["Email"] = "ada@example.com",
        ["PhoneNumber"] = "+15550100100",
        ["Password"] = "Correct-Horse-7",
        ["Description"] = "What it's for, in a sentence.",
        ["NextCursor"] = "CfDJ8Jv3xQk",
        ["CreatedAt"] = Now,
        ["UpdatedAt"] = Now.AddHours(2),
    };

    /// <summary>
    /// An ID as clients see it. Real, so an example body can be sent as it is and fails only on the ID not existing.
    /// Every strongly typed ID wraps an <see cref="Kernel.Id"/>, so one raw value stands for all of them.
    /// </summary>
    [SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
    public static string Id => ((Id)42).ToString();

    public static JsonNode? Of(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Optional<>))
            return Of(type.GetGenericArguments()[0]);

        if (type.IsAssignableTo(typeof(IStronglyTypedId)))
            return Id;

        if (type.IsEnum)
            return ValuesOfAttribute.NamesOf(type)[0];

        if (type == typeof(bool))
            return true;

        if (type == typeof(DateTime))
            return JsonSerializer.SerializeToNode(Now);

        if (InterfaceOf(type, typeof(IDictionary<,>)) is { } map)
            return Of(map.GetGenericArguments()[1]) is { } entry ? new JsonObject { ["key"] = entry } : null;

        if (type != typeof(string) && InterfaceOf(type, typeof(IEnumerable<>)) is { } list)
            return Of(list.GetGenericArguments()[0]) is { } item ? new JsonArray(item) : null;

        return type.IsClass && type != typeof(string) && type != typeof(object) ? OfObject(type) : null;
    }

    private static JsonObject OfObject(Type type)
    {
        JsonObject example = new JsonObject();

        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always })
                continue;

            if (OfMember(property) is { } value)
                example[JsonNamingPolicy.CamelCase.ConvertName(property.Name)] = value;
        }

        return example;
    }

    private static JsonNode? OfMember(PropertyInfo property)
    {
        if (property.GetCustomAttribute<ExampleAttribute>() is { } example)
            return JsonSerializer.SerializeToNode(example.Value);

        bool isList = property.PropertyType != typeof(string) && property.PropertyType.IsAssignableTo(typeof(IEnumerable));

        if (property.GetCustomAttribute<ValuesOfAttribute>() is { } values)
        {
            string name = ValuesOfAttribute.NamesOf(values.EnumType)[0];

            return isList ? new JsonArray(name) : name;
        }

        if (!isList && ByName.TryGetValue(property.Name, out object? known))
            return JsonSerializer.SerializeToNode(known);

        // Responses send IDs as strings: "id", "roleId".
        if (property.PropertyType == typeof(string) && (property.Name == "Id" || property.Name.EndsWith("Id", StringComparison.Ordinal)))
            return Id;

        return Of(property.PropertyType);
    }

    private static Type? InterfaceOf(Type type, Type openGeneric) =>
        type.GetInterfaces().Append(type).FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == openGeneric);
}
