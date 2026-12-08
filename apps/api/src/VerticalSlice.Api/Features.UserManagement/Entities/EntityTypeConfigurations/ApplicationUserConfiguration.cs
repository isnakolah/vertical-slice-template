using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfiguration;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder
            .HasKey(user => user.Id);
        
        builder
            .Property(user => user.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder
            .Property(user => user.CreatedOn)
            .IsRequired();

        builder
            .Property(user => user.LastUpdatedOn)
            .IsRequired(false);

        builder
            .Property(user => user.DeletedOn)
            .IsRequired(false);

        builder
            .Property(user => user.IsDeleted)
            .IsRequired();

        builder
            .Property(user => user.FirstName)
            .IsRequired()
            .HasMaxLength(100);

        builder
            .Property(user => user.LastName)
            .IsRequired()
            .HasMaxLength(100);

        builder
            .Property(user => user.Email)
            .IsRequired()
            .HasMaxLength(200);

        builder
            .Property(user => user.NormalizedEmail)
            .IsRequired()
            .HasMaxLength(200);

        builder
            .Property(user => user.IsEmailVerified)
            .IsRequired();

        builder
            .Property(user => user.PasswordHash)
            .IsRequired()
            .HasMaxLength(500);

        builder
            .Property(user => user.IsActive)
            .IsRequired();

        // Unique by the normalized form, so "Ann@x.com" and "ann@x.com " are one account, and lookups by it use the index.
        builder
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique();

        builder
            .Property(user => user.PhoneNumber)
            .HasMaxLength(32);

        builder
            .HasIndex(user => user.PhoneNumber);

        builder
            .HasIndex(user => user.FirstName);

        builder
            .HasIndex(user => user.LastName);

        // Covers the list's search and filters. Without the included columns, a search walks this index
        // in date order and reads the table once per row.
        builder
            .HasIndex(user => user.CreatedOn)
            .IncludeProperties(user => new { user.FirstName, user.LastName, user.Email, user.IsActive, user.IsDeleted });

        builder.HasMany(user => user.RefreshTokens)
            .WithOne(refreshToken => refreshToken.User)
            .HasForeignKey(refreshToken => refreshToken.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
