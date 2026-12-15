using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace VerticalSlice.Api;

/// <summary>The API's own services that nothing generated registers: the OpenAPI document.</summary>
public static class ServiceRegistrationExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Adds the OpenAPI document, with the conventions in <see cref="OpenApiContract"/>.</summary>
        /// <param name="configuration">The app's configuration. Not used yet.</param>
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
            genOptions.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "VerticalSlice API",
                Version = "v1",
                Description = "Every route is under /api/v1. Success bodies are the resource itself, lists are { data, nextCursor }, and every error is application/problem+json with a stable code. Responses carry Request-Id; versioned resources carry an ETag for If-Match and If-None-Match; POST and PATCH take an optional Idempotency-Key, except when signing in or registering.",
            });

            genOptions.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Description = "The accessToken from signing in, sent as Authorization: Bearer <token>. When it expires, get a new one from POST /api/v1/auth/refresh.",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            });

            // No requirement for the whole document: HttpContractOperationFilter adds one to each endpoint that needs a token.
            genOptions.AddVerticalSliceContract();
        });

        // Endpoints serialize with the HTTP JSON options. Without this, Swashbuckle reads MVC's and documents enums as integers.
        services.AddTransient<ISerializerDataContractResolver>(provider => new JsonSerializerDataContractResolver(
            provider.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions));
    }
}