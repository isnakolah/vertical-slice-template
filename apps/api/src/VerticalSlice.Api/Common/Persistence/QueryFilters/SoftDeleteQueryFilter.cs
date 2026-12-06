using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace VerticalSlice.Api;

/// <summary>
/// <see cref="QueryFilters.SoftDelete"/>: rows whose <c>IsDeleted</c> is set don't come back. Deleting through
/// the context sets it instead of removing the row (see <see cref="ApplicationDbContext.SaveChangesAsync"/>).
/// </summary>
internal static class SoftDeleteQueryFilter
{
    private const string IsDeleted = "IsDeleted";

    extension(ModelBuilder modelBuilder)
    {
        /// <summary>Adds the filter to every entity with a <c>bool IsDeleted</c>. Owned and derived types share their owner's or root's.</summary>
        public void ApplySoftDeleteFilter()
        {
            foreach (IMutableEntityType? entityType in modelBuilder.Model.GetEntityTypes().ToArray())
            {
                if (entityType.IsOwned()
                    || entityType.BaseType is not null
                    || !typeof(IBaseEntity).IsAssignableFrom(entityType.ClrType)
                    || entityType.ClrType.GetProperty(IsDeleted)?.PropertyType != typeof(bool))
                    continue;

                // entity => !EF.Property<bool>(entity, "IsDeleted")
                ParameterExpression entity = Expression.Parameter(entityType.ClrType, "entity");
                MethodCallExpression isDeleted = Expression.Call(typeof(EF), nameof(EF.Property), [typeof(bool)], entity, Expression.Constant(IsDeleted));

                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(QueryFilters.SoftDelete, Expression.Lambda(Expression.Not(isDeleted), entity));
            }
        }
    }
}
