using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        // Table & key
        builder
            .HasKey(rolePermission => rolePermission.ID);
        
        builder
            .Property(rolePermission => rolePermission.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core fields
        builder
            .Property(rolePermission => rolePermission.RoleID)
            .IsRequired();

        builder
            .Property(rolePermission => rolePermission.PermissionID)
            .IsRequired();

        // Relationships
        builder.HasOne(rolePermission => rolePermission.Role)
            .WithMany(role => role.Permissions)
            .HasForeignKey(rolePermission => rolePermission.RoleID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(rolePermission => rolePermission.Permission)
            .WithMany(permission => permission.RolePermissions)
            .HasForeignKey(rolePermission => rolePermission.PermissionID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}