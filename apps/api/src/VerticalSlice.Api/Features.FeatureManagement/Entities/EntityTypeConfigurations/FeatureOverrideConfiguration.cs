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
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId })
            .IsUnique();

        // The feature gate's lookup. The unique index above can't serve it: SQL Server builds a unique index on
        // nullable columns with a filter that both are set, and an organization's or a user's override sets only one.
        // Named, because EF keys indexes by their columns and these are the same. It covers the gate's query, the
        // soft-delete filter included, so no row is read to answer it.
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId }, "IX_FeatureOverride_Lookup")
            .IncludeProperties(o => new { o.IsEnabled, o.StartsOnUtc, o.EndsOnUtc, o.IsDeleted });

        builder
            .HasIndex(o => new { o.FeatureId, o.IsEnabled })
            .IncludeProperties(o => new { o.LastUpdatedOn, o.LastUpdatedById });
    }
}