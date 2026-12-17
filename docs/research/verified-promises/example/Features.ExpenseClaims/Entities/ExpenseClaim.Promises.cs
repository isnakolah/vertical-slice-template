using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.ExpenseClaims.Entities;

// The Promises section of docs/issues/expense-claims.md, made checkable. Each name is a line in promises.txt.
public sealed partial class ExpenseClaim : IHasPromises<ExpenseClaim>
{
    public static void Promises(Promises<ExpenseClaim> promises)
    {
        // ── Always: true of every claim, after any sequence of the actions below ──

        promises.Always("its total is the sum of its lines",
            claim => claim.TotalCents == claim.Lines.Sum(line => (long)line.AmountCents));

        promises.Always("it has 1 to 50 lines",
            claim => claim.Lines.Count is >= 1 and <= ExpenseLimits.MaxLines);

        promises.Always("only a rejected claim has a rejection reason",
            claim => claim.RejectionReason.HasValue == (claim.Status == ClaimStatus.Rejected));

        promises.Always("a decided claim says who decided and when",
            claim => IsDecided(claim) == (claim.DecidedById.HasValue && claim.DecidedOn.HasValue));

        promises.Always("nobody decides their own claim",
            claim => claim.DecidedById is null || claim.DecidedById != claim.CreatedById);

        promises.Always("only a paid claim has a payment time",
            claim => claim.PaidOn.HasValue == (claim.Status == ClaimStatus.Paid));

        // ── Can't be undone ──

        promises.Once("it is decided", IsDecided)
            .ThenAlways("it is never back in draft or review", IsDecided);

        promises.Once("it is rejected", claim => claim.Status == ClaimStatus.Rejected)
            .ThenAlways("it is never paid", claim => claim.Status != ClaimStatus.Paid);

        promises.Once("it is decided", IsDecided)
            .ThenAlways("its lines and total never change", (claim, whenDecided) =>
                claim.Lines.SequenceEqual(whenDecided.Lines) && claim.TotalCents == whenDecided.TotalCents);

        // ── Per action ──

        promises.When("a claim is created", (OrganizationId organizationId, ClaimTitle title, IReadOnlyList<ExpenseLine> lines) =>
        {
            Given("it has 1 to 50 lines", lines.Count is >= 1 and <= ExpenseLimits.MaxLines);

            ExpenseClaim claim = Create(organizationId, title, lines);

            Promise("it starts as a draft", claim.Status == ClaimStatus.Draft);
            Promise("it keeps what was sent", claim.Title == title && claim.Lines.SequenceEqual(lines));
        });

        promises.When("a claim is edited", (ExpenseClaim claim, ClaimTitle title, IReadOnlyList<ExpenseLine> lines) =>
        {
            Given("it has 1 to 50 lines", lines.Count is >= 1 and <= ExpenseLimits.MaxLines);
            ExpenseClaim before = Snapshot(claim);

            ExpenseClaimErrors.StatusConflict? error = claim.Replace(title, lines);

            if (before.Status == ClaimStatus.Draft)
                Promise("a draft takes the new title and lines",
                    error is null && claim.Title == title && claim.Lines.SequenceEqual(lines));
            else
                Promise("only a draft can be edited", error is not null && Unchanged(claim, before));
        });

        promises.When("a claim is submitted", (ExpenseClaim claim, DateTime now) =>
        {
            ExpenseClaim before = Snapshot(claim);

            ExpenseClaimErrors.StatusConflict? error = claim.Submit(now);

            if (before.Status == ClaimStatus.Draft)
                Promise("a draft goes to review, stamped now",
                    error is null && claim.Status == ClaimStatus.Submitted && claim.SubmittedOn == now);
            else if (before.Status == ClaimStatus.Submitted)
                Promise("submitting again changes nothing", error is null && Unchanged(claim, before));
            else
                Promise("a decided claim can't be submitted", error is not null && Unchanged(claim, before));
        });

        promises.When("an admin approves a claim", (ExpenseClaim claim, ApplicationUserId admin, DateTime now) =>
        {
            ExpenseClaim before = Snapshot(claim);

            Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? error = claim.Approve(admin, now);

            if (admin == before.CreatedById)
                Promise("nobody approves their own claim",
                    error is ExpenseClaimErrors.OwnClaim && Unchanged(claim, before));
            else if (before.Status == ClaimStatus.Submitted)
                Promise("a claim in review is approved by that admin, now",
                    error is null && claim.Status == ClaimStatus.Approved && claim.DecidedById == admin && claim.DecidedOn == now);
            else if (before.Status is ClaimStatus.Approved or ClaimStatus.Paid)
                Promise("approving again keeps the first decision", error is null && Unchanged(claim, before));
            else
                Promise("a draft or rejected claim can't be approved",
                    error is ExpenseClaimErrors.StatusConflict && Unchanged(claim, before));
        });

        promises.When("an admin rejects a claim", (ExpenseClaim claim, ApplicationUserId admin, DateTime now, RejectionReason reason) =>
        {
            ExpenseClaim before = Snapshot(claim);

            Errors<ExpenseClaimErrors.OwnClaim, ExpenseClaimErrors.StatusConflict>? error = claim.Reject(admin, now, reason);

            if (admin == before.CreatedById)
                Promise("nobody rejects their own claim",
                    error is ExpenseClaimErrors.OwnClaim && Unchanged(claim, before));
            else if (before.Status == ClaimStatus.Submitted)
                Promise("a claim in review is rejected with the reason given",
                    error is null && claim.Status == ClaimStatus.Rejected && claim.RejectionReason == reason);
            else if (before.Status == ClaimStatus.Rejected)
                Promise("rejecting again keeps the first decision", error is null && Unchanged(claim, before));
            else
                Promise("a draft, approved or paid claim can't be rejected",
                    error is ExpenseClaimErrors.StatusConflict && Unchanged(claim, before));
        });

        promises.When("a claim is paid", (ExpenseClaim claim, DateTime now) =>
        {
            ExpenseClaim before = Snapshot(claim);

            ExpenseClaimErrors.StatusConflict? error = claim.Pay(now);

            if (before.Status == ClaimStatus.Approved)
                Promise("an approved claim is paid, now",
                    error is null && claim.Status == ClaimStatus.Paid && claim.PaidOn == now);
            else if (before.Status == ClaimStatus.Paid)
                Promise("paying again changes nothing", error is null && Unchanged(claim, before));
            else
                Promise("only an approved claim is paid", error is not null && Unchanged(claim, before));
        });
    }

    private static bool IsDecided(ExpenseClaim claim) =>
        claim.Status is ClaimStatus.Approved or ClaimStatus.Rejected or ClaimStatus.Paid;
}
