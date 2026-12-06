using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>
/// Makes each schema say what the wire does, which Swashbuckle can't tell from a type alone:
/// <list type="bullet">
/// <item>A request body's required members are the ones its own rules refuse to go without, found by running them on an
/// empty instance. So a rule added to <c>Validate</c> is in the document on the next build.</item>
/// <item>A response's required members are the ones that are never null. The rest are left out when they're null, so no
/// response member is nullable.</item>
/// <item>An <see cref="Optional{T}"/> member is the value it wraps, as a merge patch sends it, nullable when null clears it.</item>
/// <item>Enums, and strings marked <see cref="ValuesOfAttribute"/>, list their values and say more can be added.</item>
/// </list>
/// </summary>
internal sealed class ContractSchemaFilter : ISchemaFilter
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Assembly, bool> Ours = new();

    // Types of the kernel and of any assembly built on it (an app), whose contract conventions this filter applies.
    // Framework types, such as ProblemDetails, keep the schema Swashbuckle gives them.
    private static bool IsOurs(Assembly assembly) =>
        Ours.GetOrAdd(assembly, static candidate =>
        {
            Assembly kernel = typeof(ContractSchemaFilter).Assembly;
            string? kernelName = kernel.GetName().Name;

            return candidate == kernel || candidate.GetReferencedAssemblies().Any(reference => reference.Name == kernelName);
        });

    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema concrete)
            return;

        if (context.Type.IsEnum && concrete.Enum is { Count: > 0 })
        {
            concrete.Enum = ValuesOfAttribute.NamesOf(context.Type).Select(name => (JsonNode)JsonValue.Create(name)).ToList();
            concrete.Description = ValuesOfAttribute.ExtensibleNote;
        }

        if (concrete.Properties is not { Count: > 0 } properties || !IsOurs(context.Type.Assembly))
            return;

        bool isRequest = context.Type.IsAssignableTo(typeof(IValidatable));
        HashSet<string> refusedWhenMissing = isRequest ? RefusedWhenMissing(context.Type) : [];
        HashSet<string> required = new HashSet<string>(StringComparer.Ordinal);
        NullabilityInfoContext nullability = new NullabilityInfoContext();

        foreach (PropertyInfo property in context.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);

            if (!properties.ContainsKey(name))
                continue;

            NullabilityInfo info = nullability.Create(property);
            bool isOptional = property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(Optional<>);

            if (isOptional)
            {
                info = info.GenericTypeArguments[0];
                properties[name] = context.SchemaGenerator.GenerateSchema(property.PropertyType.GetGenericArguments()[0], context.SchemaRepository);
            }

            bool acceptsNull = info.ReadState == NullabilityState.Nullable;
            bool isRequired = isRequest
                ? refusedWhenMissing.Contains(name) || property.GetCustomAttribute<RequiredMemberAttribute>() is not null
                : !acceptsNull;

            if (isRequired)
                required.Add(name);

            // Required by a rule means null is refused too; required by C# alone (`required RoleId?`) means it must be there, null or not.
            properties[name] = WithNull(properties[name], isRequest && acceptsNull && !refusedWhenMissing.Contains(name));
            Describe(properties[name], property);
        }

        concrete.Required = required.Count == 0 ? null : required;
    }

    // Only the type's own rules: a nested body's members are required by its own schema.
    private static HashSet<string> RefusedWhenMissing(Type type)
    {
        Rules rules = new Rules();
        ((IValidatable)Activator.CreateInstance(type)!).Validate(rules);

        return rules.Errors.ByField.Keys.ToHashSet(StringComparer.Ordinal);
    }

    private static IOpenApiSchema WithNull(IOpenApiSchema schema, bool acceptsNull)
    {
        // OpenAPI 3.0 can't make a $ref nullable. An ID is only a string, so a nullable one is written out in place.
        if (schema is OpenApiSchemaReference && acceptsNull && schema.Type == JsonSchemaType.String && schema.Enum is not { Count: > 0 })
            return new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Description = schema.Description };

        if (schema is OpenApiSchema { Type: { } type } concrete)
            concrete.Type = acceptsNull ? type | JsonSchemaType.Null : type & ~JsonSchemaType.Null;

        return schema;
    }

    private static void Describe(IOpenApiSchema schema, PropertyInfo property)
    {
        if (schema is not OpenApiSchema concrete)
            return;

        if (property.Name == "Password")
            concrete.Format = "password";

        if (property.GetCustomAttribute<ValuesOfAttribute>() is not { } values)
            return;

        string[] names = ValuesOfAttribute.NamesOf(values.EnumType);
        concrete.Description = $"One of {string.Join(", ", names)}. {ValuesOfAttribute.ExtensibleNote}";
    }
}

/// <summary>Leaves out the schemas nothing refers to, such as the problem types, which each response writes out in full.</summary>
internal sealed class UnusedSchemasDocumentFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        if (swaggerDoc.Components?.Schemas is not { } schemas)
            return;

        // Removing one can leave another unused, so look again until nothing changes.
        while (true)
        {
            using StringWriter text = new StringWriter();
            swaggerDoc.SerializeAsV3(new OpenApiJsonWriter(text));
            string document = text.ToString();

            string[] unused = schemas.Keys.Where(name => !document.Contains($"\"#/components/schemas/{name}\"", StringComparison.Ordinal)).ToArray();

            if (unused.Length == 0)
                return;

            foreach (string name in unused)
                schemas.Remove(name);
        }
    }
}
