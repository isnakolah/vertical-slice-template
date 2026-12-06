using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        // Table & key
        builder
            .HasKey(rolePermission => rolePermission.Id);
        
        builder
            .Property(rolePermission => rolePermission.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core fields
        builder
            .Property(rolePermission => rolePermission.RoleId)
            .IsRequired();

        builder
            .Property(rolePermission => rolePermission.PermissionId)
            .IsRequired();

        // Relationships
        builder.HasOne(rolePermission => rolePermission.Role)
            .WithMany(role => role.Permissions)
            .HasForeignKey(rolePermission => rolePermission.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(rolePermission => rolePermission.Permission)
            .WithMany(permission => permission.RolePermissions)
            .HasForeignKey(rolePermission => rolePermission.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}