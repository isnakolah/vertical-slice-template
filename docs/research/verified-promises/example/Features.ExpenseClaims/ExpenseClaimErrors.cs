using VerticalSlice.Api.Features.ExpenseClaims.Entities;

namespace VerticalSlice.Api.Features.ExpenseClaims;

/// <summary>
/// Every expected failure of an Expense Claims operation, one sealed record each. An operation lists the ones it can
/// return in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status.
/// </summary>
public static class ExpenseClaimErrors
{
    private const string Prefix = "expense_claim.";

    /// <summary>No claim has the ID, or it belongs to an organization the caller isn't in.</summary>
    public sealed record NotFound(ExpenseClaimId Id)
        : NotFoundError(Prefix + "not_found", "Expense claim not found")
    {
        public override string Detail => $"No expense claim with id '{Id}' exists in your organization.";
    }

    /// <summary>The claim's status doesn't allow the action, such as approving a draft.</summary>
    public sealed record StatusConflict(ExpenseClaimId Id, ClaimStatus Status, string Action)
        : ConflictError(Prefix + "status_conflict", "The claim's status doesn't allow this")
    {
        public override string Detail =>
            $"Expense claim '{Id}' is {Status.ToString().ToLowerInvariant()}, so it can't be {Action}.";
    }

    /// <summary>The caller made the claim, so they can't approve or reject it.</summary>
    public sealed record OwnClaim(ExpenseClaimId Id)
        : ForbiddenError(Prefix + "own_claim", "You can't decide your own claim")
    {
        public override string Detail =>
            $"You made expense claim '{Id}'. Another admin of the organization must approve or reject it.";
    }
}
