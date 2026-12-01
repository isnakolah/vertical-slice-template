using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos.ViewModels;

public sealed record TodoViewModel : IViewModel<Todo>
{
    public string Id { get; init; } = string.Empty;
    public DateTime CreatedOn { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public string Title { get; init; } = "";
    public string? Notes { get; init; }
    public bool IsCompleted { get; init; }
    public DateTime? CompletedOn { get; init; }

    public void Mapping(Profile profile)
    {
        profile.CreateMap<Todo, TodoViewModel>();
    }
}
