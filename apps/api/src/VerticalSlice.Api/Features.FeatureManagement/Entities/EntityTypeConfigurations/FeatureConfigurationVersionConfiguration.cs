using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.FeatureManagement.Entities.EntityTypeConfigurations;

internal sealed class FeatureConfigurationVersionConfiguration : IEntityTypeConfiguration<FeatureConfigurationVersion>
{
    public void Configure(EntityTypeBuilder<FeatureConfigurationVersion> builder)
    {
        builder
            .HasKey(version => version.Id);

        builder
            .Property(version => version.Id)
            .ValueGeneratedNever();

        // Seeded by the migration, so a save never has to insert it, and two servers can't race to.
        builder
            .HasData(new { Id = FeatureConfigurationVersion.SingletonId, Token = Guid.Empty });
    }
}
