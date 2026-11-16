namespace VerticalSlice.Api;

public interface IHasDomainEvent
{
    public List<INotification> Events { get; init; }
    
    public void ClearDomainEvents() => Events.Clear();
}