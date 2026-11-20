using VerticalSlice.Api.Features.Todos.Entities.EntityTypeConfigurations;

namespace VerticalSlice.Api.Features.Todos.DTOs;

/// <summary>The body for creating or updating a todo.</summary>
public sealed record TodoWriteDto
{
    public string Title { get; init; } = "";
    public string? Notes { get; init; }
}

public sealed class TodoWriteDtoValidator : AbstractValidator<TodoWriteDto>
{
    public TodoWriteDtoValidator()
    {
        RuleFor(dto => dto.Title)
            .NotEmpty()
            .MaximumLength(TodoLimits.TitleMaxLength);

        RuleFor(dto => dto.Notes)
            .MaximumLength(TodoLimits.NotesMaxLength);
    }
}
