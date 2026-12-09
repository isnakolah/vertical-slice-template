using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities.EntityTypeConfigurations;

internal sealed class FeatureOverrideConfiguration : IEntityTypeConfiguration<FeatureOverride>
{
    public void Configure(EntityTypeBuilder<FeatureOverride> builder)
    {
        builder
            .HasKey(featureOverride => featureOverride.Id);

        builder
            .Property(featureOverride => featureOverride.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Index names are left to EF, which derives them from the column names, so renaming a property
        // can't leave a stale name behind.
        // At most one live override per target: one for everyone, one per organization, one per user. An organization
        // override leaves UserId empty and a user override OrganizationId, so the index must count two empty columns as
        // equal, or it would check neither kind.
#if (UseSqlServer)
        // SQL Server counts NULLs as equal in a unique index. The filter is set explicitly because its default for a
        // unique index on nullable columns, that both are set, would leave every organization and user override unchecked.
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
#elif (UsePostgres)
        // PostgreSQL counts NULLs as distinct unless told otherwise (NULLS NOT DISTINCT, PostgreSQL 15 and later).
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("\"IsDeleted\" = FALSE");
#elif (UseSqlite)
        // SQLite always counts NULLs as distinct, so each kind of target has an index of its own, over the columns it sets.
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0 AND \"OrganizationId\" IS NULL AND \"UserId\" IS NULL");

        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0 AND \"OrganizationId\" IS NOT NULL AND \"UserId\" IS NULL");

        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.UserId })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = 0 AND \"OrganizationId\" IS NULL AND \"UserId\" IS NOT NULL");
#endif

        builder
            .HasIndex(o => new { o.FeatureId, o.IsEnabled })
            .IncludeProperties(o => new { o.LastUpdatedOn, o.LastUpdatedById });
    }
}