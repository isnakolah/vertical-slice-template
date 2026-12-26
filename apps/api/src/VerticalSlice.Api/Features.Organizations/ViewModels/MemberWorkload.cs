namespace VerticalSlice.Api.Features.Organizations.ViewModels;

/// <summary>How much one member of an organization has on their plate, counted from the todos they created in it.</summary>
public sealed record MemberWorkload
{
    public string UserId { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;

    /// <summary>Their todos that aren't completed, the overdue ones included.</summary>
    [Example(5)]
    public int OpenCount { get; init; }

    /// <summary>Their open todos that were due before today, in UTC.</summary>
    [Example(2)]
    public int OverdueCount { get; init; }

    /// <summary>Their todos completed in the period asked for.</summary>
    [Example(3)]
    public int CompletedCount { get; init; }

    /// <summary>The earliest due date among their open todos. Null when none has one.</summary>
    public DateOnly? NextDueDate { get; init; }
}
