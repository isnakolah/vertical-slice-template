using System.Collections.Frozen;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>
/// Every feature flag's configuration, as one server last loaded it. Built whole and never changed: a reload builds a new
/// one and swaps it in, so a request always decides from one consistent configuration.
/// </summary>
/// <param name="Version">The <see cref="Entities.FeatureConfigurationVersion"/> token read before the rows were.</param>
/// <param name="Features">Each feature that isn't archived, by key.</param>
public sealed record FeatureSnapshot(Guid Version, FrozenDictionary<string, FeatureRuleSet> Features)
{
    /// <summary>What a server holds before its first load succeeds. Every flag answers with its declared default.</summary>
    public static readonly FeatureSnapshot NotLoaded = new(Guid.Empty, FrozenDictionary<string, FeatureRuleSet>.Empty) { IsLoaded = false };

    public bool IsLoaded { get; private init; } = true;
}

/// <summary>One feature's stored state and its overrides, at most one per target.</summary>
public sealed record FeatureRuleSet(
    bool IsEnabled,
    bool IsKillSwitch,
    OverrideRule? System,
    FrozenDictionary<OrganizationId, OverrideRule> Organizations,
    FrozenDictionary<ApplicationUserId, OverrideRule> Users);

/// <summary>An override's state and the window, <c>[StartsOnUtc, EndsOnUtc)</c> in UTC, in which it applies.</summary>
public readonly record struct OverrideRule(bool? IsEnabled, DateTime? StartsOnUtc, DateTime? EndsOnUtc)
{
    /// <summary>The state the override sets at <paramref name="now"/>, or null when it's outside its window or sets none.</summary>
    public bool? StateAt(DateTime now) =>
        (StartsOnUtc is { } starts && starts > now) || (EndsOnUtc is { } ends && ends <= now)
            ? null
            : IsEnabled;
}

/// <summary>Why a flag has the state it has, for logs and traces.</summary>
public enum FeatureReason
{
    /// <summary>The feature's kill switch is on: off for everyone.</summary>
    KillSwitch,

    /// <summary>An override for the caller.</summary>
    User,

    /// <summary>An override for the caller's organization.</summary>
    Organization,

    /// <summary>An override for everyone.</summary>
    System,

    /// <summary>No override applies: the feature's own stored state.</summary>
    StoredDefault,

    /// <summary>The key has no row, as before startup has created it: the request's declared default.</summary>
    DeclaredDefault,

    /// <summary>This server hasn't loaded the flags yet: the request's declared default.</summary>
    NotLoaded,
}

/// <summary>A flag's state for one caller, and why.</summary>
public readonly record struct FeatureDecision(bool Enabled, FeatureReason Reason);

/// <summary>How a flag's state is decided. No I/O and no clock of its own, so a table of cases covers it.</summary>
public static class FeatureRules
{
    /// <summary>
    /// The state of <paramref name="key"/> for a caller at <paramref name="now"/>. The kill switch wins; then an override
    /// for the user, then one for their organization, then one for everyone; then the feature's stored state. An override
    /// applies only inside its window, and only if it sets a state.
    /// </summary>
    /// <param name="declaredDefault">The request's declared default, for a key with no row or a snapshot not loaded yet.</param>
    public static FeatureDecision Decide(
        FeatureSnapshot snapshot,
        string key,
        bool declaredDefault,
        OrganizationId? organizationId,
        ApplicationUserId? userId,
        DateTime now)
    {
        if (!snapshot.IsLoaded)
            return new FeatureDecision(declaredDefault, FeatureReason.NotLoaded);

        if (!snapshot.Features.TryGetValue(key, out FeatureRuleSet? feature))
            return new FeatureDecision(declaredDefault, FeatureReason.DeclaredDefault);

        if (feature.IsKillSwitch)
            return new FeatureDecision(false, FeatureReason.KillSwitch);

        if (userId is { } user && feature.Users.TryGetValue(user, out OverrideRule userRule) && userRule.StateAt(now) is { } userState)
            return new FeatureDecision(userState, FeatureReason.User);

        if (organizationId is { } organization && feature.Organizations.TryGetValue(organization, out OverrideRule organizationRule) && organizationRule.StateAt(now) is { } organizationState)
            return new FeatureDecision(organizationState, FeatureReason.Organization);

        if (feature.System?.StateAt(now) is { } systemState)
            return new FeatureDecision(systemState, FeatureReason.System);

        return new FeatureDecision(feature.IsEnabled, FeatureReason.StoredDefault);
    }
}
