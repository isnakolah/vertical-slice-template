namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Organizations
    {
        public const string Collection   = "api/v1/organizations";
        public const string Item         = "api/v1/organizations/{id}";
        public const string Suspend      = "api/v1/organizations/{id}/suspend";
        public const string Activate     = "api/v1/organizations/{id}/activate";
        public const string Members      = "api/v1/organizations/{organizationId}/members";
        public const string Member       = "api/v1/organizations/{organizationId}/members/{memberId}";
        public const string Workload     = "api/v1/organizations/{organizationId}/workload";
        public const string RescuePlan   = "api/v1/organizations/{organizationId}/rescue-plan";

        /// <summary>Where a new member is, sent in Location: the user it created. Filled from the membership's UserId.</summary>
        public const string MemberUser   = "api/v1/users/{userId}";
    }
}
