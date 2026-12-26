namespace VerticalSlice.Api.Features.Organizations.DTOs;

/// <summary>How an organization's overdue todos may be spread over the coming working days.</summary>
public sealed record RescuePlanRequestDTO : IValidatable
{
    /// <summary>True to only see the plan; false to save it.</summary>
    [Example(true)]
    public required bool Preview { get; init; }

    /// <summary>The most open todos one member may have due on one day, from 1 to 50.</summary>
    [Example(5)]
    public int MemberPerDay { get; init; } = 5;

    /// <summary>The most open todos the whole organization may have due on one day, from 1 to 1000.</summary>
    [Example(50)]
    public int OrganizationPerDay { get; init; } = 50;

    /// <summary>How many working days to plan over, from 1 to 60. The first is today, or Monday at a weekend.</summary>
    [Example(10)]
    public int WorkingDays { get; init; } = 10;

    /// <summary>The most todos to move in one request, from 1 to 500.</summary>
    [Example(200)]
    public int Limit { get; init; } = 200;

    /// <summary>The fingerprint of the plan that was previewed, to save that plan or nothing. Leave it out to save whatever the plan is now.</summary>
    public string? Fingerprint { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(MemberPerDay).Between(1, 50);
        rules.For(OrganizationPerDay).Between(1, 1000);
        rules.For(WorkingDays).Between(1, 60);
        rules.For(Limit).Between(1, 500);
        rules.For(Fingerprint).MaxLength(100);
    }
}
