using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.ExpenseClaims.Entities;

[StrongId] public readonly partial record struct ExpenseClaimId;

/// <summary>
/// A member's claim for money spent on the organization's behalf. It's drafted, submitted, then approved or rejected by
/// an admin other than its author; an approved claim is paid. Its rules are in <c>ExpenseClaim.Promises.cs</c>.
/// </summary>
public sealed partial class ExpenseClaim : IAuditableEntity<ExpenseClaimId>, IVersioned, IOrganizationOwned
{
    private ExpenseClaim()
    {
    }

    #region AuditTrail

    public ExpenseClaimId Id { get; init; }
    /// <summary>The claim's author.</summary>
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>Counts saves; the concurrency token, and the resource's ETag. Set by the database context.</summary>
    public long Version { get; init; }

    #endregion

    public OrganizationId OrganizationId { get; private set; }
    public ClaimTitle Title { get; private set; }
    public IReadOnlyList<ExpenseLine> Lines { get; private set; } = [];
    public long TotalCents { get; private set; }
    public ClaimStatus Status { get; private set; }
    public DateTime? SubmittedOn { get; private set; }
    public ApplicationUserId? DecidedById { get; private set; }
    public DateTime? DecidedOn { get; private set; }
    public RejectionReason? RejectionReason { get; private set; }
    public DateTime? PaidOn { get; private set; }

    public static ExpenseClaim Create(OrganizationId organizationId, ClaimTitle title, IReadOnlyList<ExpenseLine> lines) =>
        new()
        {
            OrganizationId = organizationId,
            Title = title,
            Lines = lines,
            TotalCents = SumOf(lines),
            Status = ClaimStatus.Draft,
        };

    public ExpenseClaimErrors.StatusConflict? Replace(ClaimTitle title, IReadOnlyList<ExpenseLine> lines)
    {
        if (Status != ClaimStatus.Draft)
            return new ExpenseClaimErrors.StatusConflict(Id, Status, "edited");

        Title = title;
        Lines = lines;
        TotalCents = SumOf(lines);

        return null;
    }

    public ExpenseClaimErrors.StatusConflict? Submit(DateTime now)
    {
        if (Status == ClaimStatus.Submitted)
            return null;

        if (Status != ClaimStatus.Draft)
            return new ExpenseClaimErrors.StatusConflict(Id, Status, "submitted");

        Status = ClaimStatus.Submitted;
        SubmittedOn = now;

        return null;
    }

    public Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? Approve(ApplicationUserId admin, DateTime now)
    {
        if (admin == CreatedById)
            return new ExpenseClaimErrors.OwnClaim(Id);

        if (Status is ClaimStatus.Approved or ClaimStatus.Paid)
            return null;

        if (Status != ClaimStatus.Submitted)
            return new ExpenseClaimErrors.StatusConflict(Id, Status, "approved");

        Status = ClaimStatus.Approved;
        DecidedById = admin;
        DecidedOn = now;

        return null;
    }

    public Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? Reject(
        ApplicationUserId admin, DateTime now, RejectionReason reason)
    {
        if (admin == CreatedById)
            return new ExpenseClaimErrors.OwnClaim(Id);

        if (Status == ClaimStatus.Rejected)
            return null;

        if (Status != ClaimStatus.Submitted)
            return new ExpenseClaimErrors.StatusConflict(Id, Status, "rejected");

        Status = ClaimStatus.Rejected;
        DecidedById = admin;
        DecidedOn = now;
        RejectionReason = reason;

        return null;
    }

    public ExpenseClaimErrors.StatusConflict? Pay(DateTime now)
    {
        if (Status == ClaimStatus.Paid)
            return null;

        if (Status != ClaimStatus.Approved)
            return new ExpenseClaimErrors.StatusConflict(Id, Status, "paid");

        Status = ClaimStatus.Paid;
        PaidOn = now;

        return null;
    }

    private static long SumOf(IReadOnlyList<ExpenseLine> lines) => lines.Sum(line => (long)line.AmountCents);
}
