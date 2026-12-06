using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>Documents strongly typed IDs as the hash strings they're sent as, not as their struct's properties.</summary>
internal sealed class StronglyTypedIdSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (!typeof(IStronglyTypedId).IsAssignableFrom(context.Type) || schema is not OpenApiSchema concrete)
            return;

        concrete.Type = JsonSchemaType.String;
        concrete.Format = null;
        concrete.Description = "An opaque ID. Send it back exactly as you got it.";
        concrete.Properties?.Clear();
        concrete.Required?.Clear();
        concrete.AdditionalPropertiesAllowed = true;
    }
}
