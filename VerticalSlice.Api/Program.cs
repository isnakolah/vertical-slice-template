using EntityFramework.Exceptions.SqlServer;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using System.Threading.RateLimiting;
using Serilog;
using Serilog.Events;

DotEnvLoader.LoadFromCurrentDirectory();

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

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

string? devDatabaseProvider = builder.Configuration.GetValue<string>("DevDatabase:Provider");
bool useInMemoryDatabase = string.Equals(devDatabaseProvider, "inmemory", StringComparison.OrdinalIgnoreCase);
Console.WriteLine($"[startup] Database provider: {(useInMemoryDatabase ? "inmemory" : "sqlserver")}");

builder.Services.AddDbContext<IApplicationDbContext, ApplicationDbContext>(options =>
{
    if (useInMemoryDatabase)
    {
        string databaseName = builder.Configuration.GetValue<string>("DevDatabase:Name") ?? "verticalslice-local-dev";
        options.UseInMemoryDatabase(databaseName);
        return;
    }

    // UseExceptionProcessor turns SQL Server's error numbers into typed exceptions (UniqueConstraintException, ...),
    // which SaveChangesOrErrorAsync returns as PersistenceErrors. The in-memory database enforces no constraints.
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"))
        .UseExceptionProcessor();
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
string[]? frontendAllowedOrigins = builder.Configuration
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

// One generated pipeline per request (handler plus the pipeline steps that apply to it), and the
// event publisher. Endpoint filters are attached per endpoint by the generated mappings.
builder.Services.AddGeneratedPipelines();

builder.Services.AddSingleton<ExceptionHandlingFilter>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<HttpExceptionAdapter>();
// Minimal APIs only throw a binding failure in Development; elsewhere they send a bare 400. Throwing everywhere lets
// HttpExceptionAdapter answer RequestErrors.Malformed in every environment.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddGeneratedExceptionHandlers();

builder.Services.AddHttpContextAccessor();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(PasswordRateLimitedAttribute.PolicyName, context =>
    {
        string? clientIp = context.Connection.RemoteIpAddress?.ToString();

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
WebApplication app = builder.Build();

// Outside the exception handler, so each request is logged with the status the client got: a malformed ID is the
// 400 it was answered with, not the 500 an exception would look like from inside.
app.UseSerilogRequestLogging(options =>
{
    // Container health checks run constantly and would otherwise fill the logs.
    options.GetLevel = (context, _, exception) =>
        exception is null && context.Response.StatusCode < 500
            ? context.Request.Path == "/health" ? LogEventLevel.Verbose : LogEventLevel.Information
            : LogEventLevel.Error;
});

// Next, so what ASP.NET or a stray fault throws anywhere below is answered as an error value, with no details.
// HttpExceptionAdapter logs the faults it turns into 500s.
app.UseExceptionHandler();

// Apply database migrations automatically on startup
using (IServiceScope scope = app.Services.CreateScope())
{
    Console.WriteLine("[startup] Applying database migrations");
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    await db.MigrateDatabaseAsync();
    Console.WriteLine("[startup] Database migrations completed");
}

Console.WriteLine("[startup] Syncing feature registry");
await app.UseFeatureManagementConfiguration();
Console.WriteLine("[startup] Feature registry sync completed");

if (app.Environment.IsDevelopment())
{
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
