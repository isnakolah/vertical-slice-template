namespace VerticalSlice.Api;

/// <summary>
/// Executes notification handlers in parallel background tasks, each with its own scope to avoid DbContext concurrency issues.
/// </summary>
public sealed class ScopedFireAndForgetPublisher(
        ILogger<ScopedFireAndForgetPublisher> logger,
        IServiceScopeFactory scopeFactory
    ) : INotificationPublisher
{
    public Task Publish(IEnumerable<NotificationHandlerExecutor> handlerExecutors, INotification notification, CancellationToken cancellationToken)
    {
        // Get the notification type to resolve handlers
        var notificationType = notification.GetType();
        
        // Fire and forget: Start handlers in a background task with a new scope
        _ = Task.Run(async () =>
        {
            // Create a new scope for handlers to avoid DbContext concurrency issues
            await using var scope = scopeFactory.CreateAsyncScope();
            
            try
            {
                // Build INotificationHandler<TNotification> type
                var handlerInterfaceType = typeof(INotificationHandler<>).MakeGenericType(notificationType);
                var enumerableHandlerType = typeof(IEnumerable<>).MakeGenericType(handlerInterfaceType);
                
                // Resolve all handlers for this notification from the new scope
                var handlers = scope.ServiceProvider.GetService(enumerableHandlerType) as IEnumerable<object>;
                
                if (handlers == null)
                {
                    logger.LogWarning("No handlers found for notification {NotificationType}", notificationType.Name);
                    return;
                }
                
                // Execute each handler in parallel
                var tasks = new List<Task>();
                foreach (var handler in handlers)
                {
                    var handleMethod = handlerInterfaceType.GetMethod(nameof(INotificationHandler<INotification>.Handle));
                    if (handleMethod != null)
                    {
                        var task = (Task)handleMethod.Invoke(handler, [notification, cancellationToken])!;
                        tasks.Add(task);
                    }
                }
                
                // Wait for all handlers to complete
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "An exception occurred publishing notification {NotificationType} in background", notificationType.Name);
            }
        }, CancellationToken.None); // Use CancellationToken.None to prevent cancellation of background work

        // Return immediately without waiting
        return Task.CompletedTask;
    }
}