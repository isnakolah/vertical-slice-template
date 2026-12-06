namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

/// <summary>
/// A feature's state for one organization or one user, after a PUT set it: <c>{ featureId, userId, enabled, updatedAt }</c>
/// (or <c>organizationId</c>). It overrides the feature's global state for them.
/// </summary>
public sealed record FeatureOverrideState
{
    public string FeatureId { get; init; } = string.Empty;
    // One of the two is sent, so the example of both PUTs shows neither.
    [Example]
    public string? OrganizationId { get; init; }
    [Example]
    public string? UserId { get; init; }
    public bool Enabled { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>A feature's kill switch, after a PUT set it: <c>{ featureId, active, updatedAt }</c>. While it's active the feature is off for everyone.</summary>
public sealed record FeatureKillSwitchState
{
    public string FeatureId { get; init; } = string.Empty;
    public bool Active { get; init; }
    public DateTime UpdatedAt { get; init; }
}
