namespace VerticalSlice.Api.Features.FeatureManagement.DTOs;

/// <summary>The state to set: <c>{ "enabled": true }</c>. Explicit, so sending it twice leaves the same state.</summary>
public sealed record FeatureStateDTO : IValidatable
{
    public bool? Enabled { get; init; }

    public void Validate(Rules rules) => rules.For(Enabled).Required();
}

/// <summary>
/// The kill switch's state: <c>{ "active": true }</c> turns the feature off for everyone, whatever its overrides say, and
/// <c>false</c> puts back what they say.
/// </summary>
public sealed record FeatureKillSwitchDTO : IValidatable
{
    public bool? Active { get; init; }

    public void Validate(Rules rules) => rules.For(Active).Required();
}
