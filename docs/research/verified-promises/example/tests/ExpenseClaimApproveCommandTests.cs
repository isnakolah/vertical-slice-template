using System.Net;
using VerticalSlice.Api.Features.ExpenseClaims.Entities;
using VerticalSlice.Api.Features.ExpenseClaims.ViewModels;

namespace VerticalSlice.Api.Tests.Integration.Features.ExpenseClaims;

/// <summary>
/// POST /api/v1/expense-claims/{id}/approve: cases E2–E6 of docs/issues/expense-claims.md. The rules of approving (own
/// claim, status, approving twice) are promises in ExpenseClaim.Promises.cs, checked there for every input. These
/// tests cover what promises can't see: the route, admin access, tenancy, the save and the response.
/// </summary>
public class ExpenseClaimApproveCommandTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    // The route is the contract; spelled out here rather than read from Routes, so these tests compile before the endpoint exists.
    private const string ApprovePath = "/api/v1/expense-claims/{id}/approve";

    [Fact(DisplayName = "E2 ExpenseClaimApproveCommand: another admin approves a submitted claim, and it's saved")]
    public async Task AnotherAdmin_ApprovesSubmittedClaim()
    {
        (HttpClient author, HttpClient admin) = await MemberAndAdminOfOneOrganization();
        ExpenseClaimViewModel claim = await SubmittedClaim(author);

        HttpResponseMessage response = await admin.PostAsync(Approve(claim.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ExpenseClaimViewModel? approved = await response.Content.ReadResourceAsync<ExpenseClaimViewModel>();
        approved!.Status.Should().Be(ClaimStatus.Approved);
        (await GetClaim(author, claim.Id)).Status.Should().Be(ClaimStatus.Approved, because: "the approval is saved");
    }

    [Fact(DisplayName = "E3 ExpenseClaimApproveCommand: an admin approving their own claim gets 403 own_claim, and nothing is saved")]
    public async Task Author_CannotApproveOwnClaim()
    {
        HttpClient adminAuthor = await AdminOfANewOrganization();
        ExpenseClaimViewModel claim = await SubmittedClaim(adminAuthor);

        HttpResponseMessage response = await adminAuthor.PostAsync(Approve(claim.Id), null);

        await response.ShouldBeProblem(HttpStatusCode.Forbidden, "expense_claim.own_claim");
        (await GetClaim(adminAuthor, claim.Id)).Status.Should().Be(ClaimStatus.Submitted);
    }

    [Fact(DisplayName = "E4 ExpenseClaimApproveCommand: a member who isn't an admin gets 403")]
    public async Task Member_CannotApprove()
    {
        (HttpClient author, HttpClient otherMember) = await TwoMembersOfOneOrganization();
        ExpenseClaimViewModel claim = await SubmittedClaim(author);

        HttpResponseMessage response = await otherMember.PostAsync(Approve(claim.Id), null);

        await response.ShouldBeProblem(HttpStatusCode.Forbidden, "request.forbidden");
    }

    [Fact(DisplayName = "E5 ExpenseClaimApproveCommand: an admin of another organization gets 404")]
    public async Task OtherOrganizationsAdmin_GetsNotFound()
    {
        (HttpClient author, _) = await MemberAndAdminOfOneOrganization();
        HttpClient outsider = await AdminOfANewOrganization();
        ExpenseClaimViewModel claim = await SubmittedClaim(author);

        HttpResponseMessage response = await outsider.PostAsync(Approve(claim.Id), null);

        await response.ShouldBeProblem(HttpStatusCode.NotFound, "expense_claim.not_found");
    }

    [Fact(DisplayName = "E6 ExpenseClaimApproveCommand: approving a draft gets 409 status_conflict")]
    public async Task Draft_CannotBeApproved()
    {
        (HttpClient author, HttpClient admin) = await MemberAndAdminOfOneOrganization();
        ExpenseClaimViewModel draft = await CreateClaim(author);

        HttpResponseMessage response = await admin.PostAsync(Approve(draft.Id), null);

        await response.ShouldBeProblem(HttpStatusCode.Conflict, "expense_claim.status_conflict");
    }

    private static string Approve(string id) => ApprovePath.Replace("{id}", id);

    // Left out of this preview: the fixture helpers (MemberAndAdminOfOneOrganization, AdminOfANewOrganization,
    // TwoMembersOfOneOrganization, CreateClaim, SubmittedClaim, GetClaim) and ShouldBeProblem.
}
