namespace VerticalSlice.Api.Features.FeatureManagement.ViewModels;

/// <summary>
/// A feature's state for one organization or one user, after a PUT set it: <c>{ featureId, userId, enabled, updatedAt }</c>
/// (or <c>organizationId</c>). It overrides the feature's global state for them.
/// </summary>
public sealed record FeatureOverrideState
{
    public string FeatureId { get; init; } = string.Empty;
    public string? OrganizationId { get; init; }
    public string? UserId { get; init; }
    public bool Enabled { get; init; }
    public DateTime UpdatedAt { get; init; }
}

/// <summary>A feature's global state, computed rather than read from one entity, so it isn't a view model. Overrides refine it: <c>{ featureId, enabled, updatedAt }</c>.</summary>
public sealed record FeatureSwitchState
{
    public string FeatureId { get; init; } = string.Empty;
    public bool Enabled { get; init; }
    public DateTime UpdatedAt { get; init; }
}
