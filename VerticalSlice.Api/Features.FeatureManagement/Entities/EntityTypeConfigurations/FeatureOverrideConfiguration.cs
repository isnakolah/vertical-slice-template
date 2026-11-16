using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities.EntityTypeConfigurations;

internal sealed class FeatureOverrideConfiguration : IEntityTypeConfiguration<FeatureOverride>
{
    public void Configure(EntityTypeBuilder<FeatureOverride> builder)
    {
        builder
            .HasKey(FeatureOverride => FeatureOverride.ID);

        builder
            .Property(featureOverride => featureOverride.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder
            .Property(featureOverride => featureOverride.RowVersion)
            .IsRowVersion();

        builder.HasIndex(o => new
            {
                o.FeatureID,
                o.Scope,
                o.OrganizationID,
                o.UserID
            })
            .IsUnique()
            .HasDatabaseName("UX_FeatureOverride_Scope");
        
        builder
            .HasIndex(o => new { o.FeatureID, o.IsEnabled })
            .HasDatabaseName("IX_FeatureOverride_FeatureID_IsEnabled")
            .IncludeProperties(o => new { o.LastUpdatedOn, o.LastUpdatedByID });
    }
}