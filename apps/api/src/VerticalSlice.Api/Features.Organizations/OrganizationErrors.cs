using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Organizations;

/// <summary>
/// Every expected failure of an Organizations operation, one sealed record each. An operation lists the ones it can
/// return in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see VerticalSlice.Kernel/Errors).
/// </summary>
public static class OrganizationErrors
{
    private const string Prefix = "organization.";

    /// <summary>No organization has the ID, or the caller isn't a member of it: the tenant filter hides those.</summary>
    public sealed record NotFound(OrganizationId Id)
        : NotFoundError(Prefix + "not_found", "Organization not found")
    {
        public override string Detail => $"No organization with id '{Id}' exists among the ones you're a member of.";
    }

    /// <summary>The role a new member is to have isn't one of the organization's. A 400 on <c>roleId</c>.</summary>
    public sealed record RoleNotFound(RoleId Id)
        : ValidationError(Prefix + "role_not_found", "Role not found in the organization", "roleId")
    {
        public override string Detail => $"The organization has no role with id '{Id}'. Send the id of one of its own roles, or leave roleId out.";
    }

    /// <summary>The slug, contact email or contact phone belongs to another organization; each one taken is named.</summary>
    public sealed record DetailsTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "details_taken", "The details are already in use"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("already in use by another organization", "Change");
    }

    /// <summary>The new member's email or phone, or their organization email or phone, is already in use; each one taken is named.</summary>
    public sealed record MemberDetailsTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "member_details_taken", "The member's details are already in use"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("already in use, by this member or another user", "Change");
    }

    /// <summary>The organization has no membership with the ID, or it was removed.</summary>
    public sealed record MemberNotFound(OrganizationUserId MemberId, OrganizationId OrganizationId)
        : NotFoundError(Prefix + "member_not_found", "Member not found in the organization")
    {
        public override string Detail => $"Organization '{OrganizationId}' has no member with id '{MemberId}'. It may have been removed already.";
    }

    /// <summary>The membership is the organization's only active admin, and removing it would leave nobody to manage it.</summary>
    public sealed record LastAdmin(OrganizationId OrganizationId)
        : ConflictError(Prefix + "last_admin", "The organization's last admin can't be removed")
    {
        public override string Detail => $"This member is the only active admin of organization '{OrganizationId}'. Make someone else an admin first.";
    }

    /// <summary>The rescue plan the caller previewed isn't the one that would be saved now: the todos changed in between.</summary>
    public sealed record RescuePlanOutdated(OrganizationId OrganizationId)
        : ConflictError(Prefix + "rescue_plan_outdated", "The rescue plan is out of date")
    {
        public override string Detail => $"The todos of organization '{OrganizationId}' changed since the plan was previewed, so nothing was saved. Preview it again.";
    }
}
