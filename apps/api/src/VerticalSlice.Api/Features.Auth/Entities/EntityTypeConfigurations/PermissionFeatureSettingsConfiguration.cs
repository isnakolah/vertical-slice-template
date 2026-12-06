using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public class PermissionFeatureSettingsConfiguration
    : IEntityTypeConfiguration<PermissionFeatureSettings>
{
    public void Configure(EntityTypeBuilder<PermissionFeatureSettings> builder)
    {
        // Primary key & table
        builder
            .HasKey(featureSettings => featureSettings.Id);
        
        builder.Property(featureSettings => featureSettings.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Feature-specific fields
        builder
            .Property(featureSettings => featureSettings.PermissionId)
            .IsRequired();

        builder
            .Property(featureSettings => featureSettings.ExpiresOn)
            .IsRequired(false);

        // Relationship to Permission
        builder
            .HasOne(featureSettings => featureSettings.Permission)
            .WithMany(permission => permission.FeatureSettings)
            .HasForeignKey(featureSettings => featureSettings.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        // TPH discriminator for derived types
        builder
            .HasDiscriminator<string>("SettingsType")
            .HasValue<AbTestSettings>("AbTest")
            .HasValue<PaywallSettings>("Paywall");
    }
}
