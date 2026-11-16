namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Features
    {
        public const string GetCurrentOrganization = "api/features/organization/me";
        public const string GetCurrentUser = "api/features/me";
        public const string GetOrganization = "api/features/organization/{organizationId}";
        public const string GetUser = "api/features/user/{userId}";
        public const string ToggleOrganization = "api/features/{featureId}/organization/{organizationId}/toggle";
        public const string ToggleUser = "api/features/{featureId}/user/{userId}/toggle";
        public const string ToggleKillSwitch = "api/features/{featureId}/kill-switch/toggle";
    }
}
