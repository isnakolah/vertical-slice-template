namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Organizations
    {
        public const string Collection   = "api/v1/organizations";
        public const string Item         = "api/v1/organizations/{id}";
        public const string Members      = "api/v1/organizations/{organizationId}/members";
        public const string Member       = "api/v1/organizations/{organizationId}/members/{memberId}";

        /// <summary>Where a new member is, sent in Location: the user it created. Filled from the membership's UserId.</summary>
        public const string MemberUser   = "api/v1/users/{userId}";
    }
}
