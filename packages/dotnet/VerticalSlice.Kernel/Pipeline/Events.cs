namespace VerticalSlice.Kernel;

/// <summary>A domain event. Its handlers run in the background, after the change that raised it is saved.</summary>
public interface INotification;

public interface INotificationHandler<in TNotification>
    where TNotification : INotification
{
    Task Handle(TNotification notification, CancellationToken cancellationToken);
}

/// <summary>
/// Starts every handler of an event on a background task with its own scope, then returns at once.
/// The implementation is generated.
/// </summary>
public interface IEventPublisher
{
    Task Publish(INotification notification, CancellationToken cancellationToken);
}
