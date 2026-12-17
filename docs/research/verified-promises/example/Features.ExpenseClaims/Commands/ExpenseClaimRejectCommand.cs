using VerticalSlice.Api.Features.ExpenseClaims.DTOs;
using VerticalSlice.Api.Features.ExpenseClaims.Entities;
using VerticalSlice.Api.Features.ExpenseClaims.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.ExpenseClaims.Commands;

using ExpenseClaimRejectOutcome = Outcome<
    ExpenseClaimViewModel,
    ExpenseClaimErrors.NotFound,
    RequestErrors.Forbidden,
    ExpenseClaimErrors.OwnClaim,
    ExpenseClaimErrors.StatusConflict,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Reject an expense claim</summary>
/// <remarks>
/// Rejects a claim in review with a reason and returns it. Only an admin of the claim's organization who didn't make the
/// claim may reject it. Rejecting a rejected claim succeeds and keeps the first decision and reason.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.ExpenseClaims.Reject, FeatureKind.Operational)]
[ActionCommand(Routes.ExpenseClaims.Reject)]
public sealed record ExpenseClaimRejectCommand(
        [FromRoute] ExpenseClaimId Id,
        [FromBody] ExpenseClaimRejectDTO Decision
    );

public sealed class ExpenseClaimRejectCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser,
        ICurrentUserAccess access,
        IDateTimeService dateTime
    ) : IRequestHandler<ExpenseClaimRejectCommand, ExpenseClaimRejectOutcome>
{
    public async Task<ExpenseClaimRejectOutcome> HandleAsync(ExpenseClaimRejectCommand request, CancellationToken cancellationToken)
    {
        (ExpenseClaim claim, ExpenseClaimErrors.NotFound? error) = await dbContext
            .GetQueryable<ExpenseClaim>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new ExpenseClaimErrors.NotFound(request.Id), cancellationToken);

        if (error is ExpenseClaimErrors.NotFound)
            return error;

        RequestErrors.Forbidden? notAdmin = await access.RequireAdminOfAsync(claim.OrganizationId, cancellationToken);

        if (notAdmin is RequestErrors.Forbidden)
            return notAdmin;

        // Promised: "nobody rejects their own claim", "a claim in review is rejected with the reason given".
        Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? refused =
            claim.Reject(currentUser.UserId, dateTime.UtcNow, request.Decision.Reason);

        if (refused is { } decisionError)
            return decisionError.PassOn<ExpenseClaimRejectOutcome>();

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<ExpenseClaimRejectOutcome>();

        return claim.ToExpenseClaimViewModel();
    }
}
