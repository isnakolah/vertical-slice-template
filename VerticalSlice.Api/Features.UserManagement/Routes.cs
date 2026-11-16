namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Users
    {
        public const string GetById                = "/api/users/{id}";
        public const string Update                 = "/api/users/{id}";
        public const string Delete                 = "/api/users/{id}";
        public const string GetCurrent             = "/api/users/me";
        public const string List                   = "/api/users";
        public const string GetPermissions         = "/api/users/{userId}/permissions";
        public const string LoginWithEmail         = "/api/users/auth/login/email";
        public const string LoginWithProvider      = "/api/users/login/provider/{provider}";
        public const string Logout                 = "/api/users/auth/logout";
        public const string ActivatePermission     = "/api/users/permissions/{id}/activate";
        public const string CreatePermission       = "/api/users/permissions";
        public const string DeactivatePermission   = "/api/users/permissions/{id}/deactivate";
        public const string UpdatePermission       = "/api/users/permissions/{id}";
        public const string RefreshAccessToken     = "/api/users/auth/refresh";
        public const string CreateRole             = "/api/users/role";
        public const string Register               = "/api/users/register";
        public const string Activate               = "/api/users/{id}/activate";
        public const string PermissionTypes        = "/api/users/permission-types";
    }
}
