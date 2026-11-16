using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Api;

/// <summary>Documents strongly typed IDs as the hash strings they're sent as, not as their struct's properties.</summary>
internal sealed class StronglyTypedIdSchemaFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (!typeof(IStronglyTypedId).IsAssignableFrom(context.Type))
            return;

        schema.Type = "string";
        schema.Format = null;
        schema.Properties.Clear();
        schema.Required.Clear();
        schema.AdditionalPropertiesAllowed = true;
    }
}
