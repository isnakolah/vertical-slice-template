using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public sealed class ApplicationUserOAuthRefreshTokenConfiguration : IEntityTypeConfiguration<ApplicationUserOAuthRefreshToken>
{
    public void Configure(EntityTypeBuilder<ApplicationUserOAuthRefreshToken> builder)
    {
        // Primary Key
        builder.HasKey(token => token.ID);

        builder.Property(token => token.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Audit fields
        builder.Property(token => token.CreatedByID);
        builder.Property(token => token.CreatedOn)
            .IsRequired();
        builder.Property(token => token.LastUpdatedByID);
        builder.Property(token => token.LastUpdatedOn);
        builder.Property(token => token.DeletedByID);
        builder.Property(token => token.DeletedOn);
        builder.Property(token => token.IsDeleted)
            .IsRequired();

        // Core fields
        builder.Property(token => token.UserId)
            .IsRequired();

        builder.Property(token => token.Provider)
            .IsRequired()
            .HasConversion<string>() // store enum as string for readability
            .HasMaxLength(100);

        builder.Property(token => token.TokenHash)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(token => token.ExpiresAt)
            .IsRequired();

        // Unique constraint: one provider per user
        builder.HasIndex(token => new { token.UserId, token.Provider })
            .IsUnique();

        // Soft delete global filter
        builder.HasQueryFilter(token => !token.IsDeleted);

        // Relationship to User (assuming navigation property named User and User has collection of ProviderOAuthTokens)
        builder.HasOne(token => token.User)
            .WithMany(user => user.OAuthRefreshTokens)
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}