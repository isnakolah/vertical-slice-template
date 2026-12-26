using System.Collections.Concurrent;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VerticalSlice.Api.Tests.Integration.Database;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>
/// The API for the request promise tests: on an in-memory database of its own, one for each request checked so no
/// request's worlds slow down another's, or on a real one (<see cref="Database.TestDatabase"/>). Every save a request
/// makes is recorded against the case that sent it (the <see cref="CaseHeader"/> header), so a refused request can be
/// shown to write nothing. The emails it sends are recorded the same way (<see cref="CaseEmails"/>), not sent.
/// </summary>
public sealed class PromiseHost : IDisposable
{
    /// <summary>The header that names the case a request belongs to.</summary>
    public const string CaseHeader = "X-Promise-Case";

    private readonly CustomWebApplicationFactory _factory = new();
    private readonly Lazy<string> _passwordHash;

    /// <summary>Starts the API on an in-memory database of its own, or on a real database.</summary>
    /// <param name="database">The real database, or <see langword="null"/> for an in-memory one.</param>
    public PromiseHost(TestDatabase? database = null)
    {
        Api = _factory.WithOwnDatabase($"request-promises-{Guid.NewGuid():N}", configure: builder => builder.ConfigureTestServices(services =>
        {
            // The app picks its provider from configuration it reads before a test's settings apply: replace it here.
            if (database is not null)
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.ConfigureDbContext<ApplicationDbContext>(options => database.UseIn(options));
            }

            services.ConfigureDbContext<ApplicationDbContext>((provider, options) =>
                options.AddInterceptors(new WriteRecorder(provider.GetRequiredService<IHttpContextAccessor>(), Writes)));

            services.AddSingleton<CaseEmails>();
            services.AddSingleton<IEmailService, RecordedEmailService>();
            services.AddSingleton<IEventPublisher, TrackedEventPublisher>();
        }));

        Client = Api.CreateClient();

        // Hashed once: at the suite's cost, a hash a person takes a noticeable part of a second.
        _passwordHash = new(() => Services.GetRequiredService<IPasswordHasherService>().HashPassword(PromiseWorld.Password));
    }

    /// <summary>Gets the API under test.</summary>
    public WebApplicationFactory<Program> Api { get; }

    /// <summary>Gets the API's services.</summary>
    public IServiceProvider Services => Api.Services;

    /// <summary>Gets a client with no one signed in; each request carries its own access token.</summary>
    public HttpClient Client { get; }

    /// <summary>Gets the saves made by each case's requests.</summary>
    public WriteLog Writes { get; } = new();

    /// <summary>Gets the emails sent by each case's requests.</summary>
    public CaseEmails Emails => Services.GetRequiredService<CaseEmails>();

    /// <summary>Gets the hash of <see cref="PromiseWorld.Password"/>, which every person in a world has.</summary>
    public string PasswordHash => _passwordHash.Value;

    public void Dispose()
    {
        Client.Dispose();
        Api.Dispose();
        _factory.Dispose();
    }
}

/// <summary>The rows each case's requests added, changed or deleted, as <c>"Modified Todo"</c>.</summary>
public sealed class WriteLog
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _writes = new();

    /// <summary>Records a write made for a case.</summary>
    public void Add(string caseId, string write) => _writes.GetOrAdd(caseId, _ => new ConcurrentQueue<string>()).Enqueue(write);

    /// <summary>Returns and forgets the writes made for a case.</summary>
    public IReadOnlyList<string> Take(string caseId) =>
        _writes.TryRemove(caseId, out ConcurrentQueue<string>? writes) ? [.. writes] : [];
}

// Runs inside the app's own SaveChangesAsync, after it stamps versions and audit fields, so every row it writes is seen.
internal sealed class WriteRecorder(IHttpContextAccessor http, WriteLog log) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Record(DbContext? context)
    {
        if (context is null || http.HttpContext is not { } request || request.Request.Headers[PromiseHost.CaseHeader].ToString() is not { Length: > 0 } caseId)
            return;

        // Only the request's own saves: an event handler it raised runs later, in a scope of its own, and what it saves
        // is that handler's to promise, not the request's.
        if (!ReferenceEquals(context, OwnContext(request)))
            return;

        foreach (EntityEntry entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                log.Add(caseId, $"{entry.State} {Owner(entry.Metadata).ClrType.Name}");
        }
    }

    private static object? OwnContext(HttpContext request)
    {
        try
        {
            return request.RequestServices.GetService(typeof(ApplicationDbContext));
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    // An owned entity, such as an organization's address, is saved as part of the entity that owns it.
    private static IReadOnlyEntityType Owner(IReadOnlyEntityType type)
    {
        while (type.FindOwnership() is { } ownership)
            type = ownership.PrincipalEntityType;

        return type;
    }
}
