namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Features
    {
        public const string Collection          = "api/v1/features";
        public const string CurrentUser         = "api/v1/features/me";
        public const string CurrentOrganization = "api/v1/features/organizations/me";
        public const string Organization        = "api/v1/features/organizations/{organizationId}";
        public const string User                = "api/v1/features/users/{userId}";
        public const string OrganizationState   = "api/v1/features/{featureId}/organizations/{organizationId}";
        public const string UserState           = "api/v1/features/{featureId}/users/{userId}";
        public const string KillSwitch          = "api/v1/features/{featureId}/kill-switch";
        public const string State               = "api/v1/features/{featureId}/state";
    }
}
