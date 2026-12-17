using VerticalSlice.Api.Features.ExpenseClaims.DTOs;
using VerticalSlice.Api.Features.ExpenseClaims.Entities;
using VerticalSlice.Api.Features.ExpenseClaims.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api.Features.ExpenseClaims.Commands;

using ExpenseClaimCreateOutcome = Outcome<
    ExpenseClaimViewModel,
    PersistenceErrors.Duplicate,
    PersistenceErrors.ReferenceMissing,
    PersistenceErrors.Changed,
    PersistenceErrors.SaveFailed,
    RequestErrors.Invalid>;

/// <summary>Create an expense claim</summary>
/// <remarks>
/// Creates a draft claim in the current user's organization and returns it, with its URL in Location. Send an
/// Idempotency-Key to retry safely.
/// </remarks>
[Authorize]
[FeatureFlag(FeatureKeys.ExpenseClaims.Create, FeatureKind.Operational)]
[CreateCommand(Routes.ExpenseClaims.Collection, location: Routes.ExpenseClaims.Item)]
public sealed record ExpenseClaimCreateCommand([FromBody] ExpenseClaimCreateDTO Claim);

public sealed class ExpenseClaimCreateCommandHandler(
        IApplicationDbContext dbContext,
        ICurrentUserService currentUser
    ) : IRequestHandler<ExpenseClaimCreateCommand, ExpenseClaimCreateOutcome>
{
    public async Task<ExpenseClaimCreateOutcome> HandleAsync(ExpenseClaimCreateCommand request, CancellationToken cancellationToken)
    {
        ExpenseClaim claim = ExpenseClaim.Create(
            organizationId: currentUser.OrganizationId,
            title: request.Claim.Title,
            lines: request.Claim.ToLines());

        dbContext.Add(claim);

        SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(cancellationToken);

        if (saveError is { } failed)
            return failed.PassOn<ExpenseClaimCreateOutcome>();

        return claim.ToExpenseClaimViewModel();
    }
}
