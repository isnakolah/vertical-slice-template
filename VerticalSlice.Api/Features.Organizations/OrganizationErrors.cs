using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations;

/// <summary>
/// Every expected failure of an Organizations operation, one sealed record each. An operation lists the ones it can
/// return in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see Common/Errors).
/// </summary>
public static class OrganizationErrors
{
    private const string Prefix = "organization.";
    private const string ConflictMessage = "The request conflicts with existing data.";

    /// <summary>No organization has the ID, or the caller isn't a member of it: the tenant filter hides those.</summary>
    public sealed record NotFound(OrganizationId Id)
        : NotFoundError(Prefix + "not_found", "Organization not found");

    /// <summary>The slug, contact email or contact phone belongs to another organization; each one taken is named.</summary>
    public sealed record DetailsTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "details_taken", ConflictMessage), IHasFieldErrors;

    /// <summary>The new member's email or phone, or their organization email or phone, is already in use; each one taken is named.</summary>
    public sealed record MemberDetailsTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "member_details_taken", ConflictMessage), IHasFieldErrors;
}
