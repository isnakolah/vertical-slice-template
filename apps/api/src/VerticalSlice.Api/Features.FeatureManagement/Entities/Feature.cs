using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

[StrongId] public readonly partial record struct FeatureId;

public sealed partial class Feature : IAuditableEntity<FeatureId>, IVersioned, IFeatureConfiguration
{
    private Feature()
    {
    }

    #region AuditTrail

    public FeatureId Id { get; init; }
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

    public string Group { get; private set; } = string.Empty;
    public string Name { get; private init; } = string.Empty;
    public string? Description { get; private set; }
    public bool IsEnabled { get; private set; }

    /// <summary>Whether the kill switch is active: the feature is off for everyone, whatever else says it's on.</summary>
    public bool IsKillSwitch { get; private set; }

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
    
    /// <summary>Archives the feature: no request declares its key any more. Kept, not deleted, so its state survives.</summary>
    public void MarkAsDeprecated()
    {
        IsDeprecated = true;
    }

    /// <summary>A request declares the archived key again: the feature comes back with the state it had.</summary>
    public void Reinstate()
    {
        IsDeprecated = false;
    }
    
    public void Enable() => SetEnabled(true);
    public void Disable() => SetEnabled(false);

    /// <summary>Sets the state the feature has for everyone without an override of their own.</summary>
    public void SetEnabled(bool enabled) => IsEnabled = enabled;

    /// <summary>Stops the feature for everyone, or lets its state and overrides decide again. Changes neither of them.</summary>
    public void SetKillSwitch(bool active) => IsKillSwitch = active;
}

