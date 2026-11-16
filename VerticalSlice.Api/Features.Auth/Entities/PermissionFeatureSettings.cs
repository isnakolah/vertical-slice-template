namespace VerticalSlice.Api.Features.UserManagement.Entities;

[StrongId] public readonly partial record struct PermissionFeatureSettingsID;

/// <summary>
/// Base settings for a permission feature (e.g. paywall, A/B test).
/// </summary>
public abstract record PermissionFeatureSettings : IAuditableEntity<PermissionFeatureSettingsID>
{
    protected PermissionFeatureSettings()
    {
    }

    #region AuditTrail

    public PermissionFeatureSettingsID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public PermissionID PermissionID { get; init; }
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