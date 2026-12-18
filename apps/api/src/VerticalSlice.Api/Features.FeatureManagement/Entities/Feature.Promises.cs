namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

// What a feature promises. Checked by property-based tests (EntityPromisesTests) and after every request about one
// (RequestPromisesTests); listed in its promise snapshot.
public sealed partial class Feature : IHasPromises<Feature>
{
    public static void Promises(Promises<Feature> promises)
    {
        promises.When("a kill switch is pulled or released", (Feature feature, bool active) =>
        {
            Feature before = Snapshot(feature);
            feature.SetKillSwitch(active);

            Promise("the kill switch is as it was last set", feature.IsKillSwitch == active);
            Promise("the kill switch changes neither whether the feature is on nor whether it's deprecated",
                feature.IsEnabled == before.IsEnabled && feature.IsDeprecated == before.IsDeprecated);
        });

        promises.When("a feature is switched on or off", (Feature feature, bool enabled) =>
        {
            Feature before = Snapshot(feature);
            feature.SetEnabled(enabled);

            Promise("a feature is as it was last switched", feature.IsEnabled == enabled);
            Promise("switching a feature on or off leaves its kill switch alone", feature.IsKillSwitch == before.IsKillSwitch);
        });

        promises.When("a feature is deprecated and reinstated", (Feature feature) =>
        {
            Feature before = Snapshot(feature);
            feature.MarkAsDeprecated();
            feature.Reinstate();

            Promise("a reinstated feature isn't deprecated, and comes back on or off and killed or not as it was",
                !feature.IsDeprecated && feature.IsEnabled == before.IsEnabled && feature.IsKillSwitch == before.IsKillSwitch);
        });
    }
}
