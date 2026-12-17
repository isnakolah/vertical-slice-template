using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

[StrongId] public readonly partial record struct FeatureOverrideId;

public sealed partial class FeatureOverride : IAuditableEntity<FeatureOverrideId>, IVersioned, IFeatureConfiguration
{
    private FeatureOverride()
    {
    }
    
    #region AuditTrail
    
    public FeatureOverrideId Id { get; init; }
    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    /// <summary>Counts saves; the concurrency token, and the resource's ETag. Set by the database context.</summary>
    public long Version { get; init; }

    #endregion

    public required FeatureId FeatureId { get; init; }
    public Feature Feature { get; init; } = null!; 

    public FeatureScope Scope { get; init; }

    public OrganizationId? OrganizationId { get; init; }
    public Organization? Organization { get; init; } = null!;

    public ApplicationUserId? UserId { get; init; }
    public ApplicationUser? User { get; init; } = null!;
    
    public bool? IsEnabled { get; private set; }
    public int? RolloutPercentage { get; init; }
    public DateTime? StartsOnUtc { get; init; }
    public DateTime? EndsOnUtc { get; init; }
    
    public static FeatureOverride Create(
        FeatureId featureId,
        FeatureScope scope,
        OrganizationId? organizationId = null,
        ApplicationUserId? userId = null,
        bool? isEnabled = null,
        int? rolloutPercentage = null,
        DateTime? startsOnUtc = null,
        DateTime? endsOnUtc = null)
    {
        return new FeatureOverride
        {
            FeatureId = featureId,
            Scope = scope,
            OrganizationId = organizationId,
            UserId = userId,
            IsEnabled = isEnabled,
            RolloutPercentage = rolloutPercentage,
            StartsOnUtc = startsOnUtc,
            EndsOnUtc = endsOnUtc
        };
    }

    public void Enable() => IsEnabled = true;
    public void Disable() => IsEnabled = false;

    /// <summary>Sets the state this override forces on its organization or user.</summary>
    public void SetEnabled(bool isEnabled) => IsEnabled = isEnabled;
}