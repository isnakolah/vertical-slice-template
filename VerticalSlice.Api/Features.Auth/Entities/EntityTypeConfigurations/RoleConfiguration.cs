using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;
public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.HasKey(role => role.ID);
        
        builder.Property(role => role.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core fields
        builder.Property(role => role.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(role => role.Description)
            .IsRequired()
            .HasMaxLength(250);

        builder.Property(role => role.IsActive)
            .IsRequired();

        // Relationship to Organization
        builder.HasOne(role => role.Organization)
            .WithMany(org => org.Roles)
            .HasForeignKey(role => role.OrganizationID)
            .OnDelete(DeleteBehavior.Cascade);

        // Relationship to UserRoles
        builder.HasMany(role => role.UserRoles)
            .WithOne(userRole => userRole.Role)
            .HasForeignKey(userRole => userRole.RoleID)
            .OnDelete(DeleteBehavior.Cascade);

        // Relationship to RolePermissions
        builder.HasMany(role => role.Permissions)
            .WithOne(permission => permission.Role)
            .HasForeignKey(permission => permission.RoleID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}