using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Api;

public static class ServiceRegistrationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection RegisterServices(IConfiguration configuration)
        {
            AddSwaggerGen(services);

            return services;
        }
    }

    private static void AddSwaggerGen(IServiceCollection services)
    {
        services.AddSwaggerGen(genOptions =>
        {
            genOptions.SwaggerDoc("v1", new OpenApiInfo { Title = "VerticalSlice API", Version = "v1" });

            genOptions.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Description = "JWT Authorization header using the Bearer scheme. Enter 'Bearer' [space] and then your token in the text input below. Example: 'Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...'",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });

            genOptions.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });

            genOptions.SchemaFilter<StronglyTypedIdSchemaFilter>();
            genOptions.OperationFilter<ErrorResponsesOperationFilter>();
            genOptions.MapType<SensitiveString>(() => new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "string"
            });
        });

        // Endpoints serialize with the HTTP JSON options. Without this, Swashbuckle reads MVC's and documents enums as integers.
        services.AddTransient<ISerializerDataContractResolver>(provider => new JsonSerializerDataContractResolver(
            provider.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions));
    }
}