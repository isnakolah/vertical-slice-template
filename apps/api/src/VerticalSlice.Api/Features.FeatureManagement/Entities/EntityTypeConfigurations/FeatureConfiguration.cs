using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities.EntityTypeConfigurations;

internal sealed class FeatureConfiguration : IEntityTypeConfiguration<Feature>
{
    public void Configure(EntityTypeBuilder<Feature> builder)
    {
        builder
            .HasKey(feature => feature.Id);

        builder
            .Property(feature => feature.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder
            .Property(feature => feature.Group)
            .HasMaxLength(128);

        builder
            .Property(feature => feature.Name)
            .HasMaxLength(256);

        builder
            .HasIndex(feature => feature.Name)
            .IsUnique();

        builder
            .Property(feature => feature.Description)
            .HasMaxLength(1024);

        builder
            .Property(feature => feature.IsDeprecated);
        
        builder
            .HasIndex(feature => feature.IsEnabled);

        builder
            .HasMany(feature => feature.FeatureOverrides)
            .WithOne(featureOverride => featureOverride.Feature)
            .HasForeignKey(featureOverride => featureOverride.FeatureId);
    }
}