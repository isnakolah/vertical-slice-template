using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement;

/// <summary>
/// Every expected failure of a UserManagement operation, one sealed record each. An operation lists the ones it can
/// return in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see VerticalSlice.Kernel/Errors).
/// </summary>
public static class UserErrors
{
    private const string Prefix = "user.";

    /// <summary>No user has the ID, or it was deleted. Also the answer for the signed-in user's own profile when it's gone.</summary>
    public sealed record NotFound(ApplicationUserId Id)
        : NotFoundError(Prefix + "not_found", "User not found")
    {
        public override string Detail => $"No user with id '{Id}' is visible to you. Check the id; GET /api/v1/users lists the users you can see.";
    }

    /// <summary>The email or phone number belongs to another user; each one taken is named.</summary>
    public sealed record DetailsTaken(ValidationErrors FieldErrors)
        : ConflictError(Prefix + "details_taken", "The details are already in use"), IHasFieldErrors
    {
        public override string Detail => FieldErrors.Summary("already in use by another user", "Change");
    }
}
