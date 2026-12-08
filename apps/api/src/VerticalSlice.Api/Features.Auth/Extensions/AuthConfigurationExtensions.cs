using System.Text;
using VerticalSlice.Api.Features.Auth.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace VerticalSlice.Api;

public static class AuthConfigurationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddAuthConfiguration(IConfiguration configuration)
        {
            RegisterHttpClients(services);
            
            services.AddSingleton<IPasswordHasherService, PasswordHasher>();
            services.AddScoped<ISignInThrottle, SignInThrottle>();
            services.AddScoped<IEmailTokenService, EmailTokenService>();
            services.AddScoped<IAccountEmailSender, AccountEmailSender>();
            services.AddScoped<ITokenGeneratorService, TokenGenerator>();
            services.AddScoped<IRefreshTokenService, RefreshTokenService>();

            // Register OAuth services
            services.AddKeyedScoped<IOAuthProviderService, FacebookOAuthService>(OAuthProvider.Facebook);
            services.AddKeyedScoped<IOAuthProviderService, GoogleOAuthService>(OAuthProvider.Google);
            services.AddKeyedScoped<IOAuthProviderService, TwitterOAuthService>(OAuthProvider.Twitter);
            services.AddKeyedScoped<IOAuthProviderService, InstagramOAuthService>(OAuthProvider.Instagram);
            services.AddKeyedScoped<IOAuthProviderService, LinkedInOAuthService>(OAuthProvider.LinkedIn);
            services.AddSingleton<IFeatureRegistry, FeatureRegistry>();
            services.AddScoped<IFeatureEvaluator, FeatureEvaluator>();
            
            services.AddScoped<IOAuthProviderServiceFactory, OAuthProviderServiceFactory>();

            AddAuthentication(services, configuration);

            services.AddAuthorization();

            return services;
        }
    }

    private static void AddAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        string jwtSecret = GetRequiredConfigurationValue(configuration, "JwtSettings:Secret");
        string jwtIssuer = GetRequiredConfigurationValue(configuration, "JwtSettings:Issuer");
        string jwtAudience = GetRequiredConfigurationValue(configuration, "JwtSettings:Audience");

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

                // Every 401 and 403 is a problem body like any other error, and a 401 keeps the Bearer challenge.
                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.Headers.WWWAuthenticate = context.AuthenticateFailure is null
                            ? "Bearer"
                            : "Bearer error=\"invalid_token\"";

                        await new RequestErrors.Unauthenticated().ToProblem().ExecuteAsync(context.HttpContext);
                    },
                    OnForbidden = context => new RequestErrors.Forbidden().ToProblem().ExecuteAsync(context.HttpContext),
                };
            });
    }

    // Throws at startup, not on a request's path: the app refuses to start without its JWT settings.
    private static string GetRequiredConfigurationValue(IConfiguration configuration, string key)
    {
        return !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException(
                $"Configuration value '{key}' must be set via .env or the process environment.");
    }

    private static void RegisterHttpClients(IServiceCollection services)
    {
        // One named client per provider, "{Provider}OAuth", which each provider's service creates.
        foreach (OAuthProvider provider in Enum.GetValues<OAuthProvider>())
        {
            if (provider == OAuthProvider.Unknown) continue;

            string clientName = $"{provider}OAuth";

            services.AddHttpClient(clientName, client =>
            {
                client.DefaultRequestHeaders.Add("User-Agent", "VerticalSlice-Api/1.0");
                client.Timeout = TimeSpan.FromSeconds(30);
            });
        }
    }
    
    
}
