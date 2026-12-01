using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos.ViewModels;

// Every member maps by name, so there's no Mapping. See TodoViewModel.Mapping.cs.
public sealed partial record TodoViewModel : IViewModel<Todo>
{
    public string Id { get; init; } = string.Empty;
    public DateTime CreatedOn { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public string Title { get; init; } = "";
    public string? Notes { get; init; }
    public bool IsCompleted { get; init; }
    public DateTime? CompletedOn { get; init; }
}
