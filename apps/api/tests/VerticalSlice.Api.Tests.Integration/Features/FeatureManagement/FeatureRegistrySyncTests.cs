using System.Reflection;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// What startup writes to the Feature table from the declared flags: a new key starts on or off as its kind says, an
/// existing feature's group and description follow the code while its enabled state stays the admins', a key no longer
/// declared is archived with its state, and one declared again comes back.
/// </summary>
public class FeatureRegistrySyncTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private sealed record SomeRequest;

    private sealed record OtherRequest;

    [Fact(DisplayName = "Feature sync: a new operational flag starts on and a new release flag starts off, with its description")]
    public void NewFeatures_StartAsTheirKindSays()
    {
        // The test context has no clock or publisher to save with: what's staged is what startup saves.
        using ApplicationDbContext db = TestDbContexts.InMemory();

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db, new Dictionary<string, Feature>(),
        [
            new FeatureInfo(typeof(SomeRequest), "Test.On", FeatureKind.Operational, "Test", Description: "Starts on"),
            new FeatureInfo(typeof(SomeRequest), "Test.Off", FeatureKind.Release, null),
        ]);
        Feature[] added = db.ChangeTracker.Entries<Feature>().Select(entry => entry.Entity).ToArray();
        Feature on = added.Single(f => f.Name == "Test.On");
        Feature off = added.Single(f => f.Name == "Test.Off");

        on.IsEnabled.Should().BeTrue();
        on.Group.Should().Be("Test");
        on.Description.Should().Be("Starts on");
        off.IsEnabled.Should().BeFalse();
        off.Group.Should().BeEmpty();
        off.Description.Should().BeNull();
    }

    [Fact(DisplayName = "Feature sync: requests sharing a key are one feature, added once")]
    public void SharedKey_IsAddedOnce()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db, new Dictionary<string, Feature>(),
        [
            new FeatureInfo(typeof(SomeRequest), "Test.Shared", FeatureKind.Operational, null),
            new FeatureInfo(typeof(OtherRequest), "Test.Shared", FeatureKind.Operational, null),
        ]);

        db.ChangeTracker.Entries<Feature>().Should().ContainSingle();
    }

    [Fact(DisplayName = "Feature sync: an existing feature takes the code's group and description and keeps its enabled state")]
    public void ExistingFeature_SyncsGroupAndDescription_KeepsEnabledState()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature existing = Feature.Create(group: "Old", name: "Test.Thing", description: "Old text", isEnabled: false);

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [existing.Name] = existing },
            [new FeatureInfo(typeof(SomeRequest), existing.Name, FeatureKind.Operational, "New", Description: "New text")]);

        existing.Group.Should().Be("New");
        existing.Description.Should().Be("New text");
        existing.IsEnabled.Should().BeFalse(because: "a kind's default applies only to a feature's first row");
        db.ChangeTracker.Entries<Feature>().Should().BeEmpty(because: "nothing new is added for a feature that has a row");
    }

    [Fact(DisplayName = "Feature sync: a description taken off the attribute leaves the stored one")]
    public void ExistingFeature_WithoutDescription_KeepsTheStoredOne()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature existing = Feature.Create(group: "G", name: "Test.Thing", description: "Kept");

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [existing.Name] = existing },
            [new FeatureInfo(typeof(SomeRequest), existing.Name, FeatureKind.Operational, "G")]);

        existing.Description.Should().Be("Kept");
    }

    [Fact(DisplayName = "Feature sync: a key no request declares is archived, keeping its state, not deleted")]
    public void UndeclaredKey_IsArchived_WithItsState()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature stale = Feature.Create(group: "", name: "Features.Auth.LoginWithEmail", isEnabled: false);
        Feature kept = Feature.Create(group: "", name: "Test.Kept");

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [stale.Name] = stale, [kept.Name] = kept },
            [new FeatureInfo(typeof(SomeRequest), kept.Name, FeatureKind.Operational, null)]);

        stale.IsDeprecated.Should().BeTrue();
        stale.IsEnabled.Should().BeFalse(because: "archiving changes nothing else about it");
        kept.IsDeprecated.Should().BeFalse();
        db.ChangeTracker.Entries<Feature>().Should().BeEmpty(because: "archiving adds and deletes nothing");
    }

    [Fact(DisplayName = "Feature sync: an archived key declared again comes back with the state it had")]
    public void ArchivedKey_DeclaredAgain_IsReinstated()
    {
        using ApplicationDbContext db = TestDbContexts.InMemory();
        Feature archived = Feature.Create(group: "", name: "Test.Back", isEnabled: false);
        archived.MarkAsDeprecated();

        FeatureManagementConfigurationExtensions.StageRegisteredFeatures(db,
            new Dictionary<string, Feature> { [archived.Name] = archived },
            [new FeatureInfo(typeof(SomeRequest), archived.Name, FeatureKind.Operational, null)]);

        archived.IsDeprecated.Should().BeFalse();
        archived.IsEnabled.Should().BeFalse(because: "it keeps the state an admin left it in, not its kind's default");
    }

    [Fact(DisplayName = "Feature registry: it lists exactly the requests with [FeatureFlag], with their declared keys")]
    public void GeneratedRegistry_ListsTheDeclaredFlags()
    {
        IReadOnlyCollection<FeatureInfo> all = factory.Services.GetRequiredService<IFeatureRegistry>().All;
        Type[] flagged = typeof(Program).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<FeatureFlagAttribute>(inherit: false) is not null)
            .ToArray();

        flagged.Should().NotBeEmpty();
        all.Select(feature => feature.RequestType).Should().BeEquivalentTo(flagged);

        foreach (FeatureInfo feature in all)
        {
            FeatureFlagAttribute declared = feature.RequestType.GetCustomAttribute<FeatureFlagAttribute>(inherit: false)!;
            feature.Key.Should().Be(declared.Key);
            feature.Kind.Should().Be(declared.Kind);
        }
    }
}
