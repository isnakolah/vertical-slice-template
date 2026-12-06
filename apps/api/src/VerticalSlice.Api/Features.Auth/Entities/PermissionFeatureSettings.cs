namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct PermissionFeatureSettingsId;

/// <summary>
/// Base settings for a permission feature (e.g. paywall, A/B test).
/// </summary>
public abstract record PermissionFeatureSettings : IAuditableEntity<PermissionFeatureSettingsId>
{
    protected PermissionFeatureSettings()
    {
    }

    #region AuditTrail

    public PermissionFeatureSettingsId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public PermissionId PermissionId { get; init; }
    public Permission Permission { get; init; } = null!;
    public DateTime? ExpiresOn { get; init; }
}

/// <summary>
/// Settings for an A/B test feature under a permission.
/// </summary>
public sealed record AbTestSettings : PermissionFeatureSettings;

/// <summary>
/// Settings for a paywall feature under a permission.
/// </summary>
public sealed record PaywallSettings : PermissionFeatureSettings;