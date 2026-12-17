using VerticalSlice.Api.Features.ExpenseClaims.Entities;

namespace VerticalSlice.Api.Features.ExpenseClaims.DTOs;

/// <summary>The body for creating a claim, or replacing a draft with PUT.</summary>
public sealed record ExpenseClaimCreateDTO : IValidatable
{
    [Example("Conference trip")]
    public required ClaimTitle Title { get; init; }
    public required IReadOnlyList<ExpenseLineDTO> Lines { get; init; }

    // Each field's own rules are in its type. Only the rule about the list as a whole is left.
    public void Validate(Rules rules)
    {
        rules.For(Lines).Must(Lines.Count is >= 1 and <= ExpenseLimits.MaxLines, "must have 1 to 50 lines");
    }

    public IReadOnlyList<ExpenseLine> ToLines() =>
        [.. Lines.Select(line => new ExpenseLine(line.Description, line.AmountCents))];
}

/// <summary>One line of a claim.</summary>
public sealed record ExpenseLineDTO
{
    [Example("Train tickets")]
    public required LineDescription Description { get; init; }
    [Example(8450)]
    public required LineAmount AmountCents { get; init; }
}

/// <summary>The body for rejecting a claim.</summary>
public sealed record ExpenseClaimRejectDTO
{
    [Example("Hotel isn't covered by the travel policy.")]
    public required RejectionReason Reason { get; init; }
}
