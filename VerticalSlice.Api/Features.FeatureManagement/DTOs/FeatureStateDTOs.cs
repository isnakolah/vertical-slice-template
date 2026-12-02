namespace VerticalSlice.Api.Features.FeatureManagement.DTOs;

/// <summary>The state to set: <c>{ "enabled": true }</c>. Explicit, so sending it twice leaves the same state.</summary>
public sealed record FeatureStateDTO : IValidatable
{
    public bool? Enabled { get; init; }

    public void Validate(Rules rules) => rules.For(Enabled).Required();
}

/// <summary>
/// The global state to set: <c>{ "enabled": false, "forceOverrides": true }</c>. With <c>forceOverrides</c>, every
/// organization and user override is set to the same state, so the feature is on or off for everyone.
/// </summary>
public sealed record FeatureSwitchDTO : IValidatable
{
    public bool? Enabled { get; init; }
    public bool ForceOverrides { get; init; }

    public void Validate(Rules rules) => rules.For(Enabled).Required();
}
