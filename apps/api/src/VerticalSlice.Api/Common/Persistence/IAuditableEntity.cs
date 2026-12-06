using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

public interface IAuditableEntity<TId> : IBaseEntity
    where TId : struct, IStronglyTypedId
{
    public TId Id { get; init; }

    public ApplicationUserId? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }

    public ApplicationUserId? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }

    public ApplicationUserId? DeletedById { get; init; }
    public DateTime? DeletedOn { get; init; }

    public bool IsDeleted { get; init; }
}
