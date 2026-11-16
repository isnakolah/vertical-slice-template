using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using MediatR.Registration;
using System.Threading.RateLimiting;
using Serilog;
using Serilog.Events;
using Microsoft.OpenApi.Models;

DotEnvLoader.LoadFromCurrentDirectory();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) =>
{
    cfg.ReadFrom.Configuration(ctx.Configuration)
        .Destructure.ByTransforming<SensitiveString>(sensitiveString => sensitiveString.ToString())
        .Enrich.FromLogContext()
        // Sinks live here, not in appsettings, so Seq can take its URL from the Seq__Url variable.
        // Console writes block, so they go through a background queue.
        .WriteTo.Async(sink => sink.Console())
        .WriteTo.Seq(ctx.Configuration.GetValue<string>("Seq:Url") ?? "http://seq:5341");
});

var devDatabaseProvider = builder.Configuration.GetValue<string>("DevDatabase:Provider");
var useInMemoryDatabase = string.Equals(devDatabaseProvider, "inmemory", StringComparison.OrdinalIgnoreCase);
Console.WriteLine($"[startup] Database provider: {(useInMemoryDatabase ? "inmemory" : "sqlserver")}");

builder.Services.AddDbContext<IApplicationDbContext, ApplicationDbContext>(options =>
{
    if (useInMemoryDatabase)
    {
        var databaseName = builder.Configuration.GetValue<string>("DevDatabase:Name") ?? "verticalslice-local-dev";
        options.UseInMemoryDatabase(databaseName);
        return;
    }

    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
});

builder.Services.ConfigureHttpJsonOptions(options => 
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddFeatureManagementConfiguration();
builder.Services.AddGeneratedOptions(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

builder.Services.AddScoped<IDateTimeService, UtcNowService>();
builder.Services.AddTransient<IEmailService, EmailService>();
builder.Services.AddTransient<ICurrentUserService, CurrentUserService>();

builder.Services.AddAuthConfiguration(builder.Configuration);
var frontendAllowedOrigins = builder.Configuration
    .GetSection("Frontend:AllowedOrigins")
    .Get<string[]>();

if (frontendAllowedOrigins is { Length: > 0 })
{
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("FrontendDevClient", policy =>
        {
            policy.WithOrigins(frontendAllowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        });
    });
}

// AddMediatR throws unless it has an assembly to scan, so handlers come from the generator and
// only MediatR's own services and the pipeline are registered here.
var mediatRConfiguration = new MediatRServiceConfiguration
{
    Lifetime = ServiceLifetime.Scoped,
    NotificationPublisherType = typeof(ScopedFireAndForgetPublisher)
};

mediatRConfiguration.AddOpenRequestPreProcessor(typeof(ValidationBehaviour<>));
mediatRConfiguration.AddOpenRequestPreProcessor(typeof(RequestLoggerBehavior<>));
mediatRConfiguration.AddOpenRequestPreProcessor(typeof(FeatureGateBehavior<>));

mediatRConfiguration.AddOpenBehavior(typeof(CachingBehavior<,>));
mediatRConfiguration.AddOpenBehavior(typeof(RequestTimerBehaviour<,>));

builder.Services.AddGeneratedRequestHandlers();
ServiceRegistrar.AddRequiredServices(builder.Services, mediatRConfiguration);

builder.Services.AddSingleton<ExceptionHandlingFilter>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, OpenApiSecurityScheme>();
        
        document.Components.SecuritySchemes.Add("Bearer", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "JWT Authorization header using the Bearer scheme. Enter your token in the text input below."
        });

        document.SecurityRequirements = new List<OpenApiSecurityRequirement>
        {
            new()
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            }
        };

        return Task.CompletedTask;
    });
});
 
builder.Services.AddGeneratedExceptionHandlers();

builder.Services.AddAutoMapper(config => config.AddGeneratedProfiles());
builder.Services.AddHttpContextAccessor();
builder.Services.AddGeneratedValidators();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(PasswordRateLimitedAttribute.PolicyName, context =>
    {
        var clientIp = context.Connection.RemoteIpAddress?.ToString();

        return clientIp is null
            ? RateLimitPartition.GetNoLimiter("unlimited")
            : RateLimitPartition.GetSlidingWindowLimiter(clientIp, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromSeconds(10),
                SegmentsPerWindow = 2,
                QueueLimit = 0
            });
    });
});

builder.Services.RegisterServices(builder.Configuration);
builder.Services.AddGeneratedCacheKeyBuilders();
builder.Services.AddSingleton<ICacheVersionStore, UserCacheVersionInMemoryStore>();

Console.WriteLine("[startup] Building web application");
var app = builder.Build();

// Apply database migrations automatically on startup
using (var scope = app.Services.CreateScope())
{
    Console.WriteLine("[startup] Applying database migrations");
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    await db.MigrateDatabaseAsync();
    Console.WriteLine("[startup] Database migrations completed");
}

Console.WriteLine("[startup] Syncing feature registry");
await app.UseFeatureManagementConfiguration();
Console.WriteLine("[startup] Feature registry sync completed");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(opt =>
    {
        opt.SwaggerEndpoint("/swagger/v1/swagger.json", "VerticalSlice.Api v1");
    });
}

if (frontendAllowedOrigins is { Length: > 0 })
{
    app.UseCors("FrontendDevClient");
}

app.UseSerilogRequestLogging(options =>
{
    // Container health checks run constantly and would otherwise fill the logs.
    options.GetLevel = (context, _, exception) =>
        exception is null && context.Response.StatusCode < 500
            ? context.Request.Path == "/health" ? LogEventLevel.Verbose : LogEventLevel.Information
            : LogEventLevel.Error;
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseHttpsRedirection();

// Health check endpoint for containers
app.MapGet("/health", () => Results.Ok("Healthy"));

app.MapEndpoints();

Console.WriteLine("[startup] Starting request pipeline");
app.Run();

public partial class Program;
