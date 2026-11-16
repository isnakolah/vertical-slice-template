using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

[StrongId] public readonly partial record struct FeatureID;

public sealed record Feature : IAuditableEntity<FeatureID>
{
    private Feature()
    {
    }

    #region AuditTrail

    public FeatureID ID { get; init; }
    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }
    public bool IsDeleted { get; init; }

    #endregion

    public string Group { get; private set; } = string.Empty;
    public string Name { get; private init; } = string.Empty;
    public string? Description { get; private set; }
    public bool IsEnabled { get; private set; }
    public bool IsKillSwitch { get; private init; }
    public bool IsDeprecated { get; private set; }
    public ICollection<FeatureOverride> FeatureOverrides { get; private init; } = new List<FeatureOverride>();
    
    public static Feature Create(
        string group,
        string name,
        string? description = null, 
        bool isEnabled = true, 
        bool isKillSwitch = false)
    {
        return new Feature
        {
            Name = name,
            Group = group,
            IsEnabled = isEnabled,
            Description = description,
            IsKillSwitch = isKillSwitch
        };
    }

    public void Update(string? group = null, string? description = null)
    {
        Group = group ?? Group;
        Description = description ?? Description;
    }
    
    public void MarkAsDeprecated()
    {
        IsDeprecated = true;
    }
    
    public void Enable() => IsEnabled = true;
    public void Disable() => IsEnabled = false;

}

