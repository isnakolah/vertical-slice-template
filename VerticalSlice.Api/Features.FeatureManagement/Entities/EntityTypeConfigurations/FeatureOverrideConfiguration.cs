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

        builder
            .Property(featureOverride => featureOverride.RowVersion)
            .IsRowVersion();

        // Index names are left to EF, which derives them from the column names, so renaming a property
        // can't leave a stale name behind.
        builder
            .HasIndex(o => new { o.FeatureId, o.Scope, o.OrganizationId, o.UserId })
            .IsUnique();

        builder
            .HasIndex(o => new { o.FeatureId, o.IsEnabled })
            .IncludeProperties(o => new { o.LastUpdatedOn, o.LastUpdatedById });
    }
}