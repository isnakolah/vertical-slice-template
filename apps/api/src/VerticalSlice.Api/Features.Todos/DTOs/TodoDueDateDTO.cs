namespace VerticalSlice.Api.Features.Todos.DTOs;

/// <summary>
/// The body for setting a todo's due date. <c>"dueDate": null</c> clears it; leaving it out is refused, so an empty body
/// never clears a date by accident.
/// </summary>
public sealed record TodoDueDateDTO : IValidatable
{
    [Example("2026-12-24")]
    public required DateOnly? DueDate { get; init; }

    // Any date will do, past ones too: a deadline already missed can still be recorded.
    public void Validate(Rules rules)
    {
    }
}
