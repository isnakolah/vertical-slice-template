using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        // Table & key
        builder.HasKey(permission => permission.ID);
        
        builder.Property(permission => permission.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core properties
        builder.Property(permission => permission.Name)
            .IsRequired()
            .HasMaxLength(100);
        builder.Property(permission => permission.Description)
            .IsRequired()
            .HasMaxLength(250);
        builder.Property(permission => permission.IsActive)
            .IsRequired();

        // Relationships
        // RolePermission relationship is configured in RolePermissionConfiguration
        
        builder.HasMany(permission => permission.FeatureSettings)
            .WithOne(featureSetting => featureSetting.Permission)
            .HasForeignKey(featureSetting => featureSetting.PermissionID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}