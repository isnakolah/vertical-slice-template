using System.Reflection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>
/// Documents <see cref="TextAttribute"/> and <see cref="NumberAttribute"/> types as the string or integer they're sent
/// as, with their rules as limits, not as their struct's properties.
/// </summary>
internal sealed class RefinedTypeSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema concrete)
            return;

        Type type = Nullable.GetUnderlyingType(context.Type) ?? context.Type;

        if (type.GetCustomAttribute<TextAttribute>() is { } text)
        {
            Reset(concrete, JsonSchemaType.String);
            concrete.MinLength = text.Blank == Blank.Refused ? 1 : null;
            concrete.MaxLength = text.MaxLength == int.MaxValue ? null : text.MaxLength;
        }
        else if (type.GetCustomAttribute<NumberAttribute>() is { } number)
        {
            Reset(concrete, JsonSchemaType.Integer);
            concrete.Format = "int64";
            concrete.Minimum = number.Min == long.MinValue ? null : number.Min.ToString(System.Globalization.CultureInfo.InvariantCulture);
            concrete.Maximum = number.Max == long.MaxValue ? null : number.Max.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static void Reset(OpenApiSchema schema, JsonSchemaType type)
    {
        schema.Type = type;
        schema.Format = null;
        schema.Properties?.Clear();
        schema.Required?.Clear();
        schema.AdditionalPropertiesAllowed = true;
    }
}
