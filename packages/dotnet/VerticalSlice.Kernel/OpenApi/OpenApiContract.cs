using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Kernel;

/// <summary>Makes an app's OpenAPI document follow the conventions every API here shares.</summary>
public static class OpenApiContract
{
    extension(SwaggerGenOptions options)
    {
        /// <summary>
        /// Documents an app's endpoints the way every API in this repo is documented, so each contract in contracts/openapi
        /// reads the same: strongly typed IDs as strings, refined types as their string or integer with limits, request schemas from their validation rules, each error response
        /// listing the codes it can carry, ETag, If-Match and Idempotency-Key where they apply, examples on every body,
        /// and no schemas nothing refers to.
        /// </summary>
        public SwaggerGenOptions AddVerticalSliceContract()
        {
            options.SchemaFilter<StronglyTypedIdSchemaFilter>();
            options.SchemaFilter<RefinedTypeSchemaFilter>();
            options.SchemaFilter<ContractSchemaFilter>();
            options.OperationFilter<ErrorResponsesOperationFilter>();
            options.OperationFilter<HttpContractOperationFilter>();
            options.DocumentFilter<UnusedSchemasDocumentFilter>();
            options.MapType<SensitiveString>(() => new OpenApiSchema { Type = JsonSchemaType.String });

            return options;
        }
    }
}
