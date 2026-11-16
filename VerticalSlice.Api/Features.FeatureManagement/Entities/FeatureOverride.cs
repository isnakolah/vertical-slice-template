using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

[StrongId] public readonly partial record struct FeatureOverrideID;

public sealed class FeatureOverride : IAuditableEntity<FeatureOverrideID>
{
    private FeatureOverride()
    {
    }
    
    #region AuditTrail
    
    public FeatureOverrideID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public required FeatureID FeatureID { get; init; }
    public Feature Feature { get; init; } = null!; 

    public FeatureScope Scope { get; init; }

    public OrganizationID? OrganizationID { get; init; }
    public Organization? Organization { get; init; } = null!;

    public ApplicationUserID? UserID { get; init; }
    public ApplicationUser? User { get; init; } = null!;
    
    public bool? IsEnabled { get; private set; }
    public int? RolloutPercentage { get; init; }
    public DateTime? StartsOnUtc { get; init; }
    public DateTime? EndsOnUtc { get; init; }
    public byte[] RowVersion { get; private set; } = [];
    
    public static FeatureOverride Create(
        FeatureID featureID,
        FeatureScope scope,
        OrganizationID? organizationID = null,
        ApplicationUserID? userID = null,
        bool? isEnabled = null,
        int? rolloutPercentage = null,
        DateTime? startsOnUtc = null,
        DateTime? endsOnUtc = null)
    {
        return new FeatureOverride
        {
            FeatureID = featureID,
            Scope = scope,
            OrganizationID = organizationID,
            UserID = userID,
            IsEnabled = isEnabled,
            RolloutPercentage = rolloutPercentage,
            StartsOnUtc = startsOnUtc,
            EndsOnUtc = endsOnUtc
        };
    }

    public void Enable() => IsEnabled = true;
    public void Disable() => IsEnabled = false;
}