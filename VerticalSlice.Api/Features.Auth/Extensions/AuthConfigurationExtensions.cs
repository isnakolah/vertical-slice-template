using System.Text;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace VerticalSlice.Api;

public static class AuthConfigurationExtensions
{
    public static IServiceCollection AddAuthConfiguration(this IServiceCollection services, IConfiguration configuration)
    {
        RegisterHttpClients(services);
        
        services.AddSingleton<IPasswordHasherService, PasswordHasher>();
        services.AddScoped<ITokenGeneratorService, TokenGenerator>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();

        // Register OAuth services
        services.AddKeyedScoped<IoAuthProviderService, FacebookOAuthService>(OAuthProvider.Facebook);
        services.AddKeyedScoped<IoAuthProviderService, GoogleOAuthService>(OAuthProvider.Google);
        services.AddKeyedScoped<IoAuthProviderService, TwitterOAuthService>(OAuthProvider.Twitter);
        services.AddKeyedScoped<IoAuthProviderService, InstagramOAuthService>(OAuthProvider.Instagram);
        services.AddKeyedScoped<IoAuthProviderService, LinkedInOAuthService>(OAuthProvider.LinkedIn);
        services.AddSingleton<IFeatureRegistry, FeatureRegistry>();
        services.AddScoped<IFeatureEvaluator, FeatureEvaluator>();
        
        services.AddScoped<IoAuthProviderServiceFactory, OAuthProviderServiceFactory>();

        AddAuthentication(services, configuration);

        services.AddAuthorization();

        return services;
    }

    private static void AddAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        var jwtSecret = GetRequiredConfigurationValue(configuration, "JwtSettings:Secret");
        var jwtIssuer = GetRequiredConfigurationValue(configuration, "JwtSettings:Issuer");
        var jwtAudience = GetRequiredConfigurationValue(configuration, "JwtSettings:Audience");

        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.RequireHttpsMetadata = true;
                options.SaveToken = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtSecret)),
                    ValidateIssuer = true,
                    ValidIssuer = jwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = jwtAudience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });
    }

    private static string GetRequiredConfigurationValue(IConfiguration configuration, string key)
    {
        return !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException(
                $"Configuration value '{key}' must be set via .env or the process environment.");
    }

    private static void RegisterHttpClients(IServiceCollection services)
    {
        // Register OAuth HttpClients dynamically using enum names
        foreach (var provider in Enum.GetValues<OAuthProvider>())
        {
            if (provider == OAuthProvider.Unknown) continue;
    
            var clientName = $"{provider}OAuth";

            services.AddHttpClient(clientName, client =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "VerticalSlice-Api/1.0");
                client.Timeout = TimeSpan.FromSeconds(30);
            });
        }
    }
    
    
}
