namespace VerticalSlice.Api.Features.ExpenseClaims.Entities;

// What each value is. The generator writes the constructor, From(...), the JSON converter, the OpenAPI schema and the
// EF converter. A request that breaks a rule gets 400 request.invalid, naming every field at fault.

/// <summary>A claim's title: not blank, at most 200 characters, stored trimmed.</summary>
[Text(MaxLength = ExpenseLimits.TitleMaxLength, Blank = Blank.Refused)]
public readonly partial record struct ClaimTitle;

/// <summary>What a line was spent on: not blank, at most 500 characters, stored trimmed.</summary>
[Text(MaxLength = ExpenseLimits.DescriptionMaxLength, Blank = Blank.Refused)]
public readonly partial record struct LineDescription;

/// <summary>Why a claim was rejected: not blank, at most 1000 characters, stored trimmed.</summary>
[Text(MaxLength = ExpenseLimits.ReasonMaxLength, Blank = Blank.Refused)]
public readonly partial record struct RejectionReason;

/// <summary>A line's amount in cents: 1 to 1,000,000.</summary>
[Number(Min = 1, Max = ExpenseLimits.LineMaxCents)]
public readonly partial record struct LineAmount;

/// <summary>One thing the money was spent on.</summary>
public sealed record ExpenseLine(LineDescription Description, LineAmount AmountCents);

public enum ClaimStatus
{
    Draft,
    Submitted,
    Approved,
    Rejected,
    Paid,
}

public static class ExpenseLimits
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 500;
    public const int ReasonMaxLength = 1000;
    public const long LineMaxCents = 1_000_000;
    public const int MaxLines = 50;
}
