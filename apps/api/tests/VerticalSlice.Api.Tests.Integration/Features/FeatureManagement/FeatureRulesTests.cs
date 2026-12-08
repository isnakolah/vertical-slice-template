using System.Collections.Frozen;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Tests.Integration.Features.FeatureManagement;

/// <summary>
/// The one place a flag's state is decided: kill switch, then the user's override, the organization's, everyone's,
/// then the stored state; an override counts only inside <c>[start, end)</c>; a key with no row, or a server that hasn't
/// loaded, answers with the declared default.
/// </summary>
public class FeatureRulesTests
{
    private const string Key = "Test.Flag";
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly OrganizationId Organization = new(10);
    private static readonly ApplicationUserId User = new(20);

    private static FeatureDecision Decide(
        bool isEnabled = true,
        bool killSwitch = false,
        OverrideRule? system = null,
        OverrideRule? organization = null,
        OverrideRule? user = null,
        bool declaredDefault = true)
    {
        FeatureRuleSet rules = new(
            isEnabled,
            killSwitch,
            system,
            (organization is { } o ? new Dictionary<OrganizationId, OverrideRule> { [Organization] = o } : []).ToFrozenDictionary(),
            (user is { } u ? new Dictionary<ApplicationUserId, OverrideRule> { [User] = u } : []).ToFrozenDictionary());
        FeatureSnapshot snapshot = new(Guid.NewGuid(), new Dictionary<string, FeatureRuleSet> { [Key] = rules }.ToFrozenDictionary());

        return FeatureRules.Decide(snapshot, Key, declaredDefault, Organization, User, Now);
    }

    private static OverrideRule On => new(true, null, null);
    private static OverrideRule Off => new(false, null, null);

    [Fact(DisplayName = "Flag rules: with no override, the stored state")]
    public void NoOverride_UsesTheStoredState()
    {
        Decide(isEnabled: false, declaredDefault: true).Should().Be(new FeatureDecision(false, FeatureReason.StoredDefault));
        Decide(isEnabled: true, declaredDefault: false).Should().Be(new FeatureDecision(true, FeatureReason.StoredDefault));
    }

    [Fact(DisplayName = "Flag rules: the kill switch wins over every override")]
    public void KillSwitch_WinsOverEverything() =>
        Decide(killSwitch: true, system: On, organization: On, user: On)
            .Should().Be(new FeatureDecision(false, FeatureReason.KillSwitch));

    [Fact(DisplayName = "Flag rules: the user's override wins over the organization's")]
    public void User_WinsOverOrganization()
    {
        Decide(isEnabled: false, organization: Off, user: On).Should().Be(new FeatureDecision(true, FeatureReason.User));
        Decide(isEnabled: true, organization: On, user: Off).Should().Be(new FeatureDecision(false, FeatureReason.User));
    }

    [Fact(DisplayName = "Flag rules: the organization's override wins over everyone's")]
    public void Organization_WinsOverSystem() =>
        Decide(isEnabled: false, system: Off, organization: On).Should().Be(new FeatureDecision(true, FeatureReason.Organization));

    [Fact(DisplayName = "Flag rules: everyone's override wins over the stored state")]
    public void System_WinsOverStoredState() =>
        Decide(isEnabled: true, system: Off).Should().Be(new FeatureDecision(false, FeatureReason.System));

    [Fact(DisplayName = "Flag rules: an override that sets no state passes to the next")]
    public void OverrideWithoutState_FallsThrough() =>
        Decide(isEnabled: false, organization: On, user: new OverrideRule(null, null, null))
            .Should().Be(new FeatureDecision(true, FeatureReason.Organization));

    [Fact(DisplayName = "Flag rules: an override applies from its start, inclusive")]
    public void Window_StartIsInclusive()
    {
        Decide(isEnabled: false, user: new OverrideRule(true, Now, null)).Reason.Should().Be(FeatureReason.User);
        Decide(isEnabled: false, user: new OverrideRule(true, Now.AddTicks(1), null)).Reason.Should().Be(FeatureReason.StoredDefault);
    }

    [Fact(DisplayName = "Flag rules: an override stops at its end, exclusive")]
    public void Window_EndIsExclusive()
    {
        Decide(isEnabled: false, user: new OverrideRule(true, null, Now.AddTicks(1))).Reason.Should().Be(FeatureReason.User);
        Decide(isEnabled: false, user: new OverrideRule(true, null, Now)).Reason.Should().Be(FeatureReason.StoredDefault);
    }

    [Fact(DisplayName = "Flag rules: a key with no row answers with the declared default")]
    public void UnknownKey_UsesTheDeclaredDefault()
    {
        FeatureSnapshot empty = new(Guid.NewGuid(), FrozenDictionary<string, FeatureRuleSet>.Empty);

        FeatureRules.Decide(empty, Key, declaredDefault: true, Organization, User, Now).Should().Be(new FeatureDecision(true, FeatureReason.DeclaredDefault));
        FeatureRules.Decide(empty, Key, declaredDefault: false, Organization, User, Now).Should().Be(new FeatureDecision(false, FeatureReason.DeclaredDefault));
    }

    [Fact(DisplayName = "Flag rules: before the first load, every flag answers with its declared default")]
    public void NotLoaded_UsesTheDeclaredDefault()
    {
        FeatureRules.Decide(FeatureSnapshot.NotLoaded, Key, declaredDefault: true, Organization, User, Now)
            .Should().Be(new FeatureDecision(true, FeatureReason.NotLoaded));
        FeatureRules.Decide(FeatureSnapshot.NotLoaded, Key, declaredDefault: false, Organization, User, Now)
            .Should().Be(new FeatureDecision(false, FeatureReason.NotLoaded));
    }

    [Fact(DisplayName = "Flag rules: a caller with no user or organization gets everyone's override")]
    public void Anonymous_GetsTheSystemOverride()
    {
        FeatureRuleSet rules = new(true, false, Off,
            new Dictionary<OrganizationId, OverrideRule> { [Organization] = On }.ToFrozenDictionary(),
            new Dictionary<ApplicationUserId, OverrideRule> { [User] = On }.ToFrozenDictionary());
        FeatureSnapshot snapshot = new(Guid.NewGuid(), new Dictionary<string, FeatureRuleSet> { [Key] = rules }.ToFrozenDictionary());

        FeatureRules.Decide(snapshot, Key, true, organizationId: null, userId: null, Now).Should().Be(new FeatureDecision(false, FeatureReason.System));
    }
}
