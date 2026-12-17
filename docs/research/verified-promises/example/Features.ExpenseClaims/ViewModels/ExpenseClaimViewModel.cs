using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.ExpenseClaims.Entities;

namespace VerticalSlice.Api.Features.ExpenseClaims.ViewModels;

/// <summary>A claim as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record ExpenseClaimViewModel : IViewModel<ExpenseClaim>, IVersioned
{
    public string Id { get; init; } = string.Empty;
    [Example("Conference trip")]
    public string Title { get; init; } = "";
    public IReadOnlyList<ExpenseLineViewModel> Lines { get; init; } = [];
    [Example(39450)]
    public long TotalCents { get; init; }
    public ClaimStatus Status { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public string? DecidedBy { get; init; }
    public DateTime? DecidedAt { get; init; }
    public string? RejectionReason { get; init; }
    public DateTime? PaidAt { get; init; }
    public DateTime CreatedAt { get; init; }
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    private static Mapping<ExpenseClaim, ExpenseClaimViewModel> Mapping => from => new()
    {
        SubmittedAt = from.SubmittedOn,
        DecidedBy = from.DecidedById?.ToString(),
        DecidedAt = from.DecidedOn,
        PaidAt = from.PaidOn,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}

/// <summary>One line of a claim, as clients see it.</summary>
public sealed partial record ExpenseLineViewModel : IViewModel<ExpenseLine>
{
    [Example("Train tickets")]
    public string Description { get; init; } = "";
    [Example(8450)]
    public long AmountCents { get; init; }
}
