namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Users
    {
        public const string Collection  = "api/v1/users";
        public const string Item        = "api/v1/users/{id}";
        public const string Current     = "api/v1/users/me";
        public const string Activate    = "api/v1/users/{id}/activate";
        public const string Permissions = "api/v1/users/{userId}/permissions";
    }
}
