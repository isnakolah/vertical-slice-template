namespace VerticalSlice.Api;

public partial class Routes
{
    /// <summary>Signing in and out, outside the users tree: these act on the caller's session, not on a user resource.</summary>
    public static class Auth
    {
        public const string Register          = "api/v1/auth/register";
        public const string Login             = "api/v1/auth/login";
        public const string LoginWithProvider = "api/v1/auth/login/{provider}";
        public const string Refresh           = "api/v1/auth/refresh";
        public const string Logout            = "api/v1/auth/logout";
        public const string ConfirmEmail      = "api/v1/auth/email/confirm";
        public const string ResendEmail       = "api/v1/auth/email/confirm/resend";
        public const string ForgotPassword    = "api/v1/auth/password/forgot";
        public const string ResetPassword     = "api/v1/auth/password/reset";
    }

    public static class Roles
    {
        public const string Collection = "api/v1/roles";
        public const string Item       = "api/v1/roles/{id}";
    }

    public static class Permissions
    {
        public const string Collection = "api/v1/permissions";
        public const string Item       = "api/v1/permissions/{id}";
        public const string Activate   = "api/v1/permissions/{id}/activate";
        public const string Deactivate = "api/v1/permissions/{id}/deactivate";
        public const string Types      = "api/v1/permissions/types";
    }
}
