using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfiguration;

public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        // Table & key
        builder
            .HasKey(userRole => userRole.Id);
        
        builder.Property(userRole => userRole.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core fields
        builder
            .Property(userRole => userRole.RoleId)
            .IsRequired();

        builder
            .Property(userRole => userRole.ApplicationUserId)
            .IsRequired();

        // Relationships
        builder.HasOne(userRole => userRole.Role)
            .WithMany(role => role.UserRoles)
            .HasForeignKey(userRole => userRole.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(userRole => userRole.ApplicationUser)
            .WithMany(user => user.Roles)
            .HasForeignKey(userRole => userRole.ApplicationUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}