using VerticalSlice.Api.Features.ExpenseClaims.Entities;
using VerticalSlice.Api.Features.ExpenseClaims.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.ExpenseClaims.Commands;

using ExpenseClaimApproveOutcome = Outcome<
    ExpenseClaimViewModel,
    ExpenseClaimErrors.NotFound,
    RequestErrors.Forbidden,
    ExpenseClaimErrors.OwnClaim,
    ExpenseClaimErrors.StatusConflict,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Approve an expense claim</summary>
/// <remarks>
/// Approves a claim in review and returns it. Only an admin of the claim's organization who didn't make the claim may
/// approve it. Approving an approved claim succeeds and keeps the first decision, so the call is safe to retry.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.ExpenseClaims.Approve, FeatureKind.Operational)]
[ActionCommand(Routes.ExpenseClaims.Approve)]
public sealed record ExpenseClaimApproveCommand([FromRoute] ExpenseClaimId Id);

public sealed class ExpenseClaimApproveCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        ICurrentUserAccess access,
        IDateTimeService dateTime
    ) : IRequestHandler<ExpenseClaimApproveCommand, ExpenseClaimApproveOutcome>
{
    public async Task<ExpenseClaimApproveOutcome> HandleAsync(ExpenseClaimApproveCommand request, CancellationToken cancellationToken)
    {
        (ExpenseClaim claim, ExpenseClaimErrors.NotFound? error) = await dbContext
            .GetQueryable<ExpenseClaim>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new ExpenseClaimErrors.NotFound(request.Id), cancellationToken);

        if (error is ExpenseClaimErrors.NotFound)
            return error;

        RequestErrors.Forbidden? notAdmin = await access.RequireAdminOfAsync(claim.OrganizationId, cancellationToken);

        if (notAdmin is RequestErrors.Forbidden)
            return notAdmin;

        // Promised: "nobody approves their own claim", "approving again keeps the first decision".
        Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? refused =
            claim.Approve(currentUser.UserId, dateTime.UtcNow);

        if (refused is { } decisionError)
            return decisionError.PassOn<ExpenseClaimApproveOutcome>();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<ExpenseClaimApproveOutcome>();

        return claim.ToExpenseClaimViewModel();
    }
}
