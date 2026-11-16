using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfiguration;

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        // Table & key
        builder
            .HasKey(userRole => userRole.ID);
        
        builder.Property(userRole => userRole.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core fields
        builder
            .Property(userRole => userRole.RoleID)
            .IsRequired();

        builder
            .Property(userRole => userRole.ApplicationUserID)
            .IsRequired();

        // Relationships
        builder.HasOne(userRole => userRole.Role)
            .WithMany(role => role.UserRoles)
            .HasForeignKey(userRole => userRole.RoleID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(userRole => userRole.ApplicationUser)
            .WithMany(user => user.Roles)
            .HasForeignKey(userRole => userRole.ApplicationUserID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}