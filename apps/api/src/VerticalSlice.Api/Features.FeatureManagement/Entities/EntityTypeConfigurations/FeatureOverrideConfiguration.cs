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
        // At most one live override per target: one for everyone, one per organization, one per user. The filter is
        // set explicitly because SQL Server's default for a unique index on nullable columns, that both are set, would
        // leave every organization and user override unchecked, as each sets only one of them. SQL Server counts NULLs
        // as equal in a unique index, which is what makes the empty column part of the target here.
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder
            .HasIndex(o => new { o.FeatureId, o.IsEnabled })
            .IncludeProperties(o => new { o.LastUpdatedOn, o.LastUpdatedById });
    }
}