using System.Collections.Concurrent;
using System.Reflection;
// The app's global alias for what IEmailService.SendAsync returns; global aliases don't cross assemblies.
using SendEmailErrors = VerticalSlice.Kernel.Errors<
    VerticalSlice.Api.EmailErrors.RecipientInvalid,
    VerticalSlice.Api.EmailErrors.SubjectMissing,
    VerticalSlice.Api.EmailErrors.NotConfigured,
    VerticalSlice.Api.EmailErrors.SendFailed>;

namespace VerticalSlice.Api.Tests.Integration.PromiseChecking;

/// <summary>
/// The addresses each case's requests emailed, whether from the request or from the handlers of the events it raised.
/// Those run in the background, so <see cref="TakeAsync"/> waits for them rather than for a guessed time.
/// </summary>
public sealed class CaseEmails(IHttpContextAccessor http)
{
    private static readonly AsyncLocal<string?> HandledCase = new();

    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _sent = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<Task>> _handling = new();

    /// <summary>Gets the case the running code belongs to: the event handler's, or else the request's.</summary>
    public string? CurrentCase =>
        HandledCase.Value ?? (http.HttpContext?.Request.Headers[PromiseHost.CaseHeader].ToString() is { Length: > 0 } caseId ? caseId : null);

    /// <summary>Records an email sent by the running code.</summary>
    /// <param name="address">Who it went to.</param>
    public void Add(string address)
    {
        if (CurrentCase is { } caseId)
            _sent.GetOrAdd(caseId, _ => new ConcurrentQueue<string>()).Enqueue(address);
    }

    /// <summary>Runs an event's handlers in the background, as part of the case that raised it.</summary>
    /// <param name="handle">Runs the handlers.</param>
    public void Run(Func<Task> handle)
    {
        string? caseId = CurrentCase;

        Task handling = Task.Run(async () =>
        {
            HandledCase.Value = caseId;
            await handle();
        });

        if (caseId is not null)
            _handling.GetOrAdd(caseId, _ => new ConcurrentQueue<Task>()).Enqueue(handling);
    }

    /// <summary>Waits for a case's event handlers, then returns and forgets the addresses it emailed, each once.</summary>
    /// <param name="caseId">The case.</param>
    public async Task<IReadOnlyList<string>> TakeAsync(string caseId)
    {
        // A handler can raise events of its own, so until none is left.
        while (_handling.TryGetValue(caseId, out ConcurrentQueue<Task>? handling) && handling.TryDequeue(out Task? next))
            await next;

        _handling.TryRemove(caseId, out _);

        return _sent.TryRemove(caseId, out ConcurrentQueue<string>? sent) ? [.. sent.Distinct(StringComparer.OrdinalIgnoreCase)] : [];
    }
}

/// <summary>Records each email instead of sending it.</summary>
internal sealed class RecordedEmailService(CaseEmails emails) : IEmailService
{
    public Task<SendEmailErrors?> SendAsync(string toEmail, string subject, string htmlMessage)
    {
        emails.Add(toEmail);
        return Task.FromResult<SendEmailErrors?>(null);
    }
}

/// <summary>
/// Runs an event's handlers as the app's generated publisher does, in the background and in a scope of their own, but
/// so that a test can wait for them. The app's own starts them and forgets them.
/// </summary>
internal sealed class TrackedEventPublisher(IServiceScopeFactory scopes, CaseEmails emails, ILogger<TrackedEventPublisher> logger) : IEventPublisher
{
    private static readonly MethodInfo HandleEvent =
        typeof(TrackedEventPublisher).GetMethod(nameof(HandleAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;

    public Task Publish(INotification notification, CancellationToken cancellationToken)
    {
        emails.Run(() => (Task)HandleEvent.MakeGenericMethod(notification.GetType()).Invoke(this, [notification])!);
        return Task.CompletedTask;
    }

    private async Task HandleAsync<TNotification>(TNotification notification) where TNotification : INotification
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();

        try
        {
            await Task.WhenAll(scope.ServiceProvider.GetServices<INotificationHandler<TNotification>>()
                .Select(handler => handler.Handle(notification, CancellationToken.None)));
        }
        catch (Exception error)
        {
            logger.LogError(error, "The handlers of {Event} failed", typeof(TNotification).Name);
        }
    }
}
