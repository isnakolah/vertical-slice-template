#if (UseSqlServer)
using EntityFramework.Exceptions.SqlServer;
#elif (UsePostgres)
using EntityFramework.Exceptions.PostgreSQL;
#elif (UseSqlite)
using EntityFramework.Exceptions.Sqlite;
#endif
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.FeatureManagement;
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
Console.WriteLine($"[startup] Database provider: {(useInMemoryDatabase ? "inmemory" : DatabaseProvider.Name)}");

builder.Services.AddDbContext<IApplicationDbContext, ApplicationDbContext>(options =>
{
    if (useInMemoryDatabase)
    {
        string databaseName = builder.Configuration.GetValue<string>("DevDatabase:Name") ?? "verticalslice-local-dev";
        options.UseInMemoryDatabase(databaseName);
        return;
    }

    string? connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

    // UseExceptionProcessor turns the database's error codes into typed exceptions (UniqueConstraintException, ...),
    // which SaveChangesOrErrorAsync returns as PersistenceErrors. The in-memory database enforces no constraints.
#if (UseSqlServer)
    options.UseSqlServer(connectionString)
        .UseExceptionProcessor();
#elif (UsePostgres)
    options.UseNpgsql(connectionString)
        .UseExceptionProcessor();
#elif (UseSqlite)
    options.UseSqlite(connectionString)
        .UseExceptionProcessor();
#endif
});

// camelCase members (the web default), enums as strings, and null members left out rather than sent as null.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});
builder.Services.AddFeatureManagementConfiguration();
builder.Services.AddGeneratedOptions(builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();

builder.Services.AddVerticalSliceKernel();
builder.Services.AddTransient<IEmailService, EmailService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<ICurrentUserAccess, CurrentUserAccess>();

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
string? problemTypeBaseUri = builder.Configuration.GetValue<string>(ProblemDetailsConventions.TypeBaseUriKey);
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context => ProblemDetailsConventions.Customize(context, problemTypeBaseUri));

// Page cursors are protected so a client can't read or alter them.
builder.Services.AddDataProtection();
builder.Services.AddSingleton<ICursorCodec, DataProtectionCursorCodec>();
builder.Services.AddExceptionHandler<HttpExceptionAdapter>();
// Minimal APIs only throw a binding failure in Development; elsewhere they send a bare 400. Throwing everywhere lets
// HttpExceptionAdapter answer RequestErrors.Malformed in every environment.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddGeneratedExceptionHandlers();

builder.Services.AddHttpContextAccessor();
builder.Services.AddRateLimiter(options =>
{
    // 429 with Retry-After and a request.rate_limited problem, never ASP.NET's default bare 503.
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = RateLimitConventions.OnRejected;

    // Per signed-in user, or per IP for anonymous requests (sign-in, registration): see RateLimitConventions.PartitionOf.
    options.AddPolicy(PasswordRateLimitedAttribute.PolicyName, context =>
        RateLimitConventions.PartitionOf(context) is { } partition
            ? RateLimitPartition.GetSlidingWindowLimiter(partition, _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromSeconds(10),
                SegmentsPerWindow = 2,
                QueueLimit = 0
            })
            : RateLimitPartition.GetNoLimiter("unidentified"));
});

builder.Services.RegisterServices(builder.Configuration);
builder.Services.AddGeneratedCacheKeyBuilders();
builder.Services.AddSingleton<ICacheVersionStore, UserCacheVersionInMemoryStore>();

Console.WriteLine("[startup] Building web application");
WebApplication app = builder.Build();

// First, so every response, a fault's included, carries Request-Id and the default cache and security headers.
app.UseMiddleware<ApiHeadersMiddleware>();

// Outside the exception handler, so each request is logged with the status the client got: a malformed ID is the
// 400 it was answered with, not the 500 an exception would look like from inside.
app.UseSerilogRequestLogging(options =>
{
    // Container health checks run constantly and would otherwise fill the logs.
    options.GetLevel = (context, _, exception) =>
        exception is null && context.Response.StatusCode < 500
            ? context.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose : LogEventLevel.Information
            : LogEventLevel.Error;

    // RequestName: which request the endpoint maps, so the log can be searched by feature rather than path.
    options.EnrichDiagnosticContext = RequestLogging.Enrich;
});

// Next, so what ASP.NET or a stray fault throws anywhere below is answered as an error value, with no details.
// HttpExceptionAdapter logs the faults it turns into 500s.
app.UseExceptionHandler();

// What routing refuses before any endpoint runs (no such path, method or content type) gets a problem body too.
app.UseStatusCodePages(StatusCodeProblems.WriteAsync);

// Apply database migrations automatically on startup
using (IServiceScope scope = app.Services.CreateScope())
{
    Console.WriteLine("[startup] Applying database migrations");
    ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    await db.MigrateDatabaseAsync();
    Console.WriteLine("[startup] Database migrations completed");
}

// `dotnet VerticalSlice.Api.dll grant-system-admin <email>`: changes the database and exits, without serving requests.
if (SystemAdminCommand.IsRequested(args))
{
    Environment.ExitCode = await SystemAdminCommand.RunAsync(args, app.Services);
    return;
}

// `dotnet run -- seed large`: fills the database with made-up organizations, people and todos, and exits.
if (SeedCommand.IsRequested(args))
{
    Environment.ExitCode = await SeedCommand.RunAsync(args, builder.Configuration, app.Environment, app.Services);
    return;
}

Console.WriteLine("[startup] Syncing feature registry");
await app.UseFeatureManagementConfiguration();
Console.WriteLine("[startup] Feature registry sync completed");

// Only for the in-memory database, which the command above can't reach: it lives and dies with this process.
if (useInMemoryDatabase)
{
    await SystemAdminCommand.SeedForInMemoryDatabaseAsync(builder.Configuration, app.Services);
    await SeedCommand.SeedForInMemoryDatabaseAsync(builder.Configuration, app.Services);
}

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

// After CORS, so a browser can read the problem, and before anything that could change data.
app.UseMiddleware<AcceptMiddleware>();

// After authentication, so a signed-in caller is limited by user rather than by IP.
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseHttpsRedirection();

// Health check endpoint for containers. Unversioned, outside the API's contract.
app.MapGet("/health", () => TypedResults.Ok(HealthStatus.Healthy))
    .WithName("Health")
    .WithSummary("Check the API is up")
    .WithDescription("For container and load balancer probes. Not versioned, and needs no token.")
    // The exception handler answers any fault here, as everywhere, with a 500 server.error problem.
    .ProducesErrors<Outcome<HealthStatus, ServerErrors.Unexpected>>();

// Readiness: whether this server can decide feature flags from stored state yet. Until its first load succeeds it
// serves with each flag's declared default, so a load balancer should wait for it.
app.MapGet("/health/ready", (IFeatureSnapshot flags) =>
        (flags.Current.IsLoaded ? (Outcome<HealthStatus, FeatureErrors.NotLoaded>)HealthStatus.Healthy : new FeatureErrors.NotLoaded())
            .ToHttpResult(static status => TypedResults.Ok(status)))
    .WithName("Ready")
    .WithSummary("Check the API is ready for traffic")
    .WithDescription("For readiness probes: 200 once this server has loaded the feature flags, a 503 feature.not_loaded problem until then. Not versioned, and needs no token.")
    .ProducesErrors<Outcome<HealthStatus, FeatureErrors.NotLoaded, ServerErrors.Unexpected>>();

app.MapEndpoints();

Console.WriteLine("[startup] Starting request pipeline");
app.Run();

