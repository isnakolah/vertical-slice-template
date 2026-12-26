namespace VerticalSlice.Api.Features.Organizations.ViewModels;

/// <summary>Where an organization's overdue todos go, previewed or saved.</summary>
public sealed record RescuePlan
{
    /// <summary>True when nothing was saved.</summary>
    public bool Preview { get; init; }

    /// <summary>Identifies exactly these moves. Send it back to save this plan and no other.</summary>
    public string Fingerprint { get; init; } = string.Empty;

    /// <summary>The todos given a new due date.</summary>
    [Example(12)]
    public int MovedCount { get; init; }

    /// <summary>The overdue todos that had a day, but came after the limit. Send the request again to move them.</summary>
    [Example(0)]
    public int WaitingCount { get; init; }

    /// <summary>The overdue todos no day had room for.</summary>
    [Example(3)]
    public int NoRoomCount { get; init; }

    /// <summary>Every working day planned over, earliest first.</summary>
    public IReadOnlyList<RescueDay> Days { get; init; } = [];

    /// <summary>Every member with something overdue, by last name, then first name, then ID.</summary>
    public IReadOnlyList<RescuedMember> Members { get; init; } = [];
}

/// <summary>One working day of a rescue plan.</summary>
public sealed record RescueDay
{
    public DateOnly Date { get; init; }

    /// <summary>The todos the plan moves to this day.</summary>
    [Example(4)]
    public int MovedCount { get; init; }

    /// <summary>All the organization's open todos due this day, the moved ones included.</summary>
    [Example(9)]
    public int TotalCount { get; init; }
}

/// <summary>What a rescue plan does for one member.</summary>
public sealed record RescuedMember
{
    public string UserId { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;

    /// <summary>Their todos the plan moves.</summary>
    [Example(4)]
    public int MovedCount { get; init; }

    /// <summary>Their overdue todos it leaves, waiting or without room.</summary>
    [Example(1)]
    public int LeftCount { get; init; }

    /// <summary>The last day the plan gives them a todo. Null when it moves none.</summary>
    public DateOnly? LastDay { get; init; }
}
