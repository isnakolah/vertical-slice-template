namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

// What an override promises. Checked by property-based tests (EntityPromisesTests); listed in its promise snapshot.
public sealed partial class FeatureOverride : IHasPromises<FeatureOverride>
{
    public static void Promises(Promises<FeatureOverride> promises)
    {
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
