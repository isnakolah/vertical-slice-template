using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services.Models;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// What startup writes to the Feature table from the generated registry: a new feature starts on or off as its
/// <c>[FeatureMetadata]</c> says, and an existing feature's group and description follow the code while its enabled
/// state stays the admins'.
/// </summary>
public class FeatureRegistrySyncTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private sealed record SomeRequest;

    [Fact(DisplayName = "Feature sync: a new feature is created enabled or disabled as its metadata says, with its description")]
    public void NewFeatures_HonourEnabledByDefault_AndDescription()
    {
        // The test context has no clock or publisher to save with: what's staged is what startup saves.
        using ApplicationDbContext db = TestDbContexts.InMemory();

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db, new Dictionary<string, Feature>(),
        [
            new FeatureInfo(typeof(SomeRequest), "Features.Test.On", "Test", EnabledByDefault: true, Description: "Starts on"),
            new FeatureInfo(typeof(SomeRequest), "Features.Test.Off", null, EnabledByDefault: false),
        ]);
        Feature[] added = db.ChangeTracker.Entries<Feature>().Select(entry => entry.Entity).ToArray();
        Feature on = added.Single(f => f.Name == "Features.Test.On");
        Feature off = added.Single(f => f.Name == "Features.Test.Off");

        on.IsEnabled.Should().BeTrue();
        on.Group.Should().Be("Test");
        on.Description.Should().Be("Starts on");
        off.IsEnabled.Should().BeFalse();
        off.Group.Should().BeEmpty();
        off.Description.Should().BeNull();
    }

    [Fact(DisplayName = "Feature sync: an existing feature takes the code's group and description and keeps its enabled state")]
    public void ExistingFeature_SyncsGroupAndDescription_KeepsEnabledState()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature existing = Feature.Create(group: "Old", name: "Features.Test.Thing", description: "Old text", isEnabled: false);

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [existing.Name] = existing },
            [new FeatureInfo(typeof(SomeRequest), existing.Name, "New", EnabledByDefault: true, Description: "New text")]);

        existing.Group.Should().Be("New");
        existing.Description.Should().Be("New text");
        existing.IsEnabled.Should().BeFalse(because: "enabledByDefault applies only to a feature's first row");
        db.ChangeTracker.Entries<Feature>().Should().BeEmpty(because: "nothing new is added for a feature that has a row");
    }

    [Fact(DisplayName = "Feature sync: a description taken off the metadata leaves the stored one")]
    public void ExistingFeature_WithoutDescription_KeepsTheStoredOne()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature existing = Feature.Create(group: "G", name: "Features.Test.Thing", description: "Kept");

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [existing.Name] = existing },
            [new FeatureInfo(typeof(SomeRequest), existing.Name, "G", EnabledByDefault: true)]);

        existing.Description.Should().Be("Kept");
    }

    [Fact(DisplayName = "Feature registry: a request without [FeatureMetadata] starts enabled")]
    public void GeneratedRegistry_RequestsWithoutMetadata_StartEnabled()
    {
        IReadOnlyCollection<FeatureInfo> all = factory.Services.GetRequiredService<IFeatureRegistry>().All;

        all.Should().NotBeEmpty();
        all.Should().OnlyContain(feature => feature.EnabledByDefault,
            because: "no request in the API carries [FeatureMetadata], and without it a feature must start on, or every gated endpoint would answer 403");
    }
}
