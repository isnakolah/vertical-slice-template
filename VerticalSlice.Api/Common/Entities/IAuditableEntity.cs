using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

public interface IAuditableEntity<TId> : IBaseEntity
    where TId : struct, IStronglyTypedId
{
    public TId ID { get; init; }

    public ApplicationUserID? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }

    public ApplicationUserID? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }

    public ApplicationUserID? DeletedByID { get; init; }
    public DateTime? DeletedOn { get; init; }

    public bool IsDeleted { get; init; }
}
