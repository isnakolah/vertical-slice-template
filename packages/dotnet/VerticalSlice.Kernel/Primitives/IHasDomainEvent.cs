namespace VerticalSlice.Kernel;

/// <summary>An entity that raises events, which are published after it's saved.</summary>
public interface IHasDomainEvent
{
    /// <summary>Gets the events raised since the last save.</summary>
    public List<INotification> Events { get; init; }

    /// <summary>Clears the events. Called by the save once it has collected them.</summary>
    public void ClearDomainEvents() => Events.Clear();
}
