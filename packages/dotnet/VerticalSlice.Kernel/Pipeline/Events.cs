namespace VerticalSlice.Kernel;

/// <summary>A domain event. Its handlers run in the background, after the change that raised it is saved.</summary>
public interface INotification;

/// <summary>Handles an event on a background task, in its own scope. An event can have several handlers.</summary>
/// <typeparam name="TNotification">The event type, which must be sealed.</typeparam>
public interface INotificationHandler<in TNotification>
    where TNotification : INotification
{
    /// <summary>Handles the event.</summary>
    /// <param name="notification">The event.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <remarks>Exceptions are logged and the event isn't retried.</remarks>
    Task Handle(TNotification notification, CancellationToken cancellationToken);
}

/// <summary>
/// Starts every handler of an event on a background task with its own scope, then returns at once.
/// The implementation is generated.
/// </summary>
public interface IEventPublisher
{
    /// <summary>Publishes an event without waiting for its handlers.</summary>
    /// <param name="notification">The event to publish.</param>
    /// <param name="cancellationToken">A cancellation token, which isn't passed on to the handlers.</param>
    /// <remarks>Publish after saving. Events raised by an entity are published by the save itself.</remarks>
    Task Publish(INotification notification, CancellationToken cancellationToken);
}
