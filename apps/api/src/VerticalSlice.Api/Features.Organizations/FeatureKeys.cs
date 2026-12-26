namespace VerticalSlice.Api;

// Each value is a row in the Feature table, holding the flag's overrides and kill switch. Never change a value once
// shipped: the old row is archived and the stored state is lost. Renaming a constant is safe.
public static partial class FeatureKeys
{
    public static class Organizations
    {
        public const string GetMemberList = "Features.Organizations.OrganizationMemberGetList";
        public const string GetList       = "Features.Organizations.OrganizationGetList";
        public const string GetWorkload   = "Features.Organizations.OrganizationWorkload";
        public const string RescuePlan    = "Features.Organizations.OrganizationRescuePlan";
    }
}
