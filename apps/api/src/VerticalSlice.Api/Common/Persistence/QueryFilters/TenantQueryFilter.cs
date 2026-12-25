using System.Reflection;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace VerticalSlice.Api;

/// <summary>
/// <see cref="QueryFilters.Tenant"/>: a user sees only the organizations they're an active member of, unless one is
/// suspended, and only the rows of those organizations. It covers <see cref="Organization"/> and every
/// <see cref="IOrganizationOwned"/> entity, such as todos.
/// </summary>
/// <remarks>
/// <para>
/// Reads only. Writes are scoped because a handler loads what it changes through a filtered query first: a todo
/// of another organization isn't found, so it's a 404, the same as one that doesn't exist.
/// </para>
/// <para>
/// With no signed-in user, a filtered query throws instead of returning nothing, so a background job or
/// anonymous endpoint that forgets about tenants fails loudly. A query that's meant to cross tenants, such as
/// sign-in or a uniqueness check, says so with <c>IgnoreQueryFilters([QueryFilters.Tenant])</c>.
/// </para>
/// <para>
/// The filter reads <see cref="ApplicationDbContext.TenantUserId"/> through the context passed in here. EF
/// swaps that for the context running each query, and sends the user's ID as a SQL parameter, so the compiled
/// query is shared and each request gets its own user.
/// </para>
/// </remarks>
internal static class TenantQueryFilter
{
    private static readonly MethodInfo ScopeToOrganizationMethod =
        typeof(TenantQueryFilter).GetMethod(nameof(ScopeToOrganization), BindingFlags.NonPublic | BindingFlags.Static)!;

    extension(ModelBuilder modelBuilder)
    {
        public void ApplyTenantFilter(ApplicationDbContext context)
        {
            // Membership rows are checked as deleted explicitly, not left to their soft-delete filter: a query that
            // turns soft delete off, such as PageAsync looking up its cursor, mustn't count a deleted membership.
            modelBuilder.Entity<Organization>().HasQueryFilter(QueryFilters.Tenant, organization =>
                organization.Status != OrganizationStatus.Suspended
                && context.Set<OrganizationUser>().Any(member =>
                    member.OrganizationId == organization.Id
                    && member.UserId == context.TenantUserId
                    && member.Status == OrganizationUserStatus.Active
                    && !member.IsDeleted));

            foreach (IMutableEntityType? entityType in modelBuilder.Model.GetEntityTypes().ToArray())
            {
                if (entityType.BaseType is null && !entityType.IsOwned() && typeof(IOrganizationOwned).IsAssignableFrom(entityType.ClrType))
                    ScopeToOrganizationMethod.MakeGenericMethod(entityType.ClrType).Invoke(null, [modelBuilder, context]);
            }
        }
    }

    private static void ScopeToOrganization<TEntity>(ModelBuilder modelBuilder, ApplicationDbContext context) where TEntity : class, IOrganizationOwned
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(QueryFilters.Tenant, row =>
            context.Set<OrganizationUser>().Any(member =>
                member.OrganizationId == EF.Property<OrganizationId>(row, nameof(IOrganizationOwned.OrganizationId))
                && member.UserId == context.TenantUserId
                && member.Status == OrganizationUserStatus.Active
                && !member.IsDeleted
                // By ID, not through member.Organization, whose tenant filter would come along with it.
                && !context.Set<Organization>().IgnoreQueryFilters(new[] { QueryFilters.Tenant }).Any(organization =>
                    organization.Id == member.OrganizationId && organization.Status == OrganizationStatus.Suspended)));
    }
}
