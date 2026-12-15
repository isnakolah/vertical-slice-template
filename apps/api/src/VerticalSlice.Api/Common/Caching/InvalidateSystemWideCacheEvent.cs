namespace VerticalSlice.Api;

/// <summary>Invalidates everything cached for everyone. Publish it after the save.</summary>
public sealed record InvalidateSystemWideCacheEvent 
    : INotification;