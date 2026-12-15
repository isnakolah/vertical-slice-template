using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

/// <summary>An entity that records who added, changed and deleted it, and when.</summary>
/// <typeparam name="TId">The entity's ID type.</typeparam>
/// <remarks>The save sets every one of these, so entities and handlers never do.</remarks>
public interface IAuditableEntity<TId> : IBaseEntity
    where TId : struct, IStronglyTypedId
{
    /// <summary>Gets the ID, which the database assigns when the entity is first saved.</summary>
    public TId Id { get; init; }

    /// <summary>Gets the user who added the row, or an ID with no value if nobody was signed in.</summary>
    public ApplicationUserId? CreatedById { get; init; }

    /// <summary>Gets when the row was added, in UTC.</summary>
    public DateTime CreatedOn { get; init; }

    /// <summary>Gets the user who last changed the row, or null if it hasn't changed.</summary>
    public ApplicationUserId? LastUpdatedById { get; init; }

    /// <summary>Gets when the row was last changed, in UTC, or null if it hasn't changed.</summary>
    public DateTime? LastUpdatedOn { get; init; }

    /// <summary>Gets the user who deleted the row, or null if it isn't deleted.</summary>
    public ApplicationUserId? DeletedById { get; init; }

    /// <summary>Gets when the row was deleted, in UTC, or null if it isn't deleted.</summary>
    public DateTime? DeletedOn { get; init; }

    /// <summary>Gets whether the row is deleted. Queries leave deleted rows out.</summary>
    public bool IsDeleted { get; init; }
}
