using VerticalSlice.Api.Features.ExpenseClaims.Entities;
using VerticalSlice.Api.Features.ExpenseClaims.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.ExpenseClaims.Commands;

using ExpenseClaimSubmitOutcome = Outcome<
    ExpenseClaimViewModel,
    ExpenseClaimErrors.NotFound,
    ExpenseClaimErrors.StatusConflict,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed>;

/// <summary>Submit an expense claim</summary>
/// <remarks>
/// Sends a draft claim for an admin to review and returns it. Submitting a claim that's already in review succeeds and
/// changes nothing, so the call is safe to retry.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.ExpenseClaims.Submit, FeatureKind.Operational)]
[ActionCommand(Routes.ExpenseClaims.Submit)]
public sealed record ExpenseClaimSubmitCommand([FromRoute] ExpenseClaimId Id);

public sealed class ExpenseClaimSubmitCommandHandler(
        IApplicationDbContext dbContext,
        IDateTimeService dateTime
    ) : IRequestHandler<ExpenseClaimSubmitCommand, ExpenseClaimSubmitOutcome>
{
    public async Task<ExpenseClaimSubmitOutcome> HandleAsync(ExpenseClaimSubmitCommand request, CancellationToken cancellationToken)
    {
        (ExpenseClaim claim, ExpenseClaimErrors.NotFound? error) = await dbContext
            .GetQueryable<ExpenseClaim>()
            .FirstOrErrorAsync(existing => existing.Id == request.Id, () => new ExpenseClaimErrors.NotFound(request.Id), cancellationToken);

        if (error is ExpenseClaimErrors.NotFound)
            return error;

        // Promised: "a draft goes to review, stamped now", "submitting again changes nothing".
        ExpenseClaimErrors.StatusConflict? conflict = claim.Submit(dateTime.UtcNow);

        if (conflict is ExpenseClaimErrors.StatusConflict)
            return conflict;

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<ExpenseClaimSubmitOutcome>();

        return claim.ToExpenseClaimViewModel();
    }
}
