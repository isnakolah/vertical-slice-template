namespace VerticalSlice.Api;

public partial class Routes
{
    public static class Organizations
    {
        public const string Create         = "organizations";
        public const string GetById        = "api/organization/{id}";
        public const string CreateUser     = "api/organization/{organizationId}/user";
    }
}
