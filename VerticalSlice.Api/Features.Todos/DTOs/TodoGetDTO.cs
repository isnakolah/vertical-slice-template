using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos.DTOs;

public sealed record TodoGetDto : IReadDto<Todo>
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
        profile.CreateMap<Todo, TodoGetDto>();
    }
}
