using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

// What an override promises. Checked by property-based tests (EntityPromisesTests); listed in its promise snapshot.
public sealed partial class FeatureOverride : IHasPromises<FeatureOverride>
{
    public static void Promises(Promises<FeatureOverride> promises)
    {
        promises.Always("it's for exactly whom its scope names: everyone, one organization or one user", featureOverride => featureOverride.Scope switch
        {
            FeatureScope.System => featureOverride.OrganizationId is null && featureOverride.UserId is null,
            FeatureScope.Organization => featureOverride.OrganizationId is not null && featureOverride.UserId is null,
            FeatureScope.User => featureOverride.UserId is not null && featureOverride.OrganizationId is null,
            _ => false,
        });

        promises.When("an override is made for a user", (ApplicationUserId user, FeatureId feature, bool enabled) =>
        {
            FeatureOverride featureOverride = ForUser(user, feature, enabled);

            Promise("an override made for a user is theirs, for that feature, set as asked",
                featureOverride.Scope == FeatureScope.User && featureOverride.UserId == user && featureOverride.FeatureId == feature && featureOverride.IsEnabled == enabled);
        });

        promises.When("an override is made for an organization", (OrganizationId organization, FeatureId feature, bool enabled) =>
        {
            FeatureOverride featureOverride = ForOrganization(organization, feature, enabled);

            Promise("an override made for an organization is its own, for that feature, set as asked",
                featureOverride.Scope == FeatureScope.Organization && featureOverride.OrganizationId == organization && featureOverride.FeatureId == feature && featureOverride.IsEnabled == enabled);
        });

        promises.When("an override is set", (FeatureOverride featureOverride, bool enabled) =>
        {
            FeatureOverride before = Snapshot(featureOverride);
            featureOverride.SetEnabled(enabled);

            Promise("an override forces the state it was last set to", featureOverride.IsEnabled == enabled);
            Promise("setting an override changes neither its scope nor whom it's for",
                featureOverride.Scope == before.Scope && featureOverride.OrganizationId == before.OrganizationId && featureOverride.UserId == before.UserId);
        });
    }
}
