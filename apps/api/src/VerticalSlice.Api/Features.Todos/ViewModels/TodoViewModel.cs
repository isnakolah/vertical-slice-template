using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Todos.Entities;

namespace VerticalSlice.Api.Features.Todos.ViewModels;

/// <summary>A todo as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record TodoViewModel : IViewModel<Todo>, IVersioned
{
    public string Id { get; init; } = string.Empty;
    [Example("Write the API contract")]
    public string Title { get; init; } = "";
    [Example("One page, with examples.")]
    public string? Notes { get; init; }
    public bool Completed { get; init; }
    [Example("2026-12-01T11:30:00Z")]
    public DateTime? CompletedAt { get; init; }
    [Example("2026-12-24")]
    public DateOnly? DueDate { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    private static Mapping<Todo, TodoViewModel> Mapping => from => new()
    {
        Completed = from.IsCompleted,
        CompletedAt = from.CompletedOn,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
