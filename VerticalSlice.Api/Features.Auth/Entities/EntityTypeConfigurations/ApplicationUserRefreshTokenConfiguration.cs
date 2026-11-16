using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public sealed class ApplicationUserRefreshTokenConfiguration : IEntityTypeConfiguration<ApplicationUserRefreshToken>
{
    public void Configure(EntityTypeBuilder<ApplicationUserRefreshToken> builder)
    {
        builder
            .HasKey(refreshToken => refreshToken.ID);
        
        builder.Property(refreshToken => refreshToken.ID)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder.ToTable("ApplicationUserRefreshTokens");

        builder.Property(refreshToken => refreshToken.TokenHash)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(refreshToken => refreshToken.ExpiresAt)
            .IsRequired();

        builder.Property(refreshToken => refreshToken.RevokedAt)
            .IsRequired(false);

        builder.Property(refreshToken => refreshToken.ReplacedByTokenId)
            .IsRequired(false);

        builder.Property(refreshToken => refreshToken.CreatedOn)
            .IsRequired();

        builder.Property(refreshToken => refreshToken.LastUpdatedOn)
            .IsRequired(false);

        builder.Property(refreshToken => refreshToken.DeletedOn)
            .IsRequired(false);

        builder.Property(refreshToken => refreshToken.IsDeleted)
            .IsRequired();

        builder.HasIndex(refreshToken => refreshToken.TokenHash)
            .IsUnique();

        builder.HasOne(refreshToken => refreshToken.User)
            .WithMany(user => user.RefreshTokens)
            .HasForeignKey(refreshToken => refreshToken.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(refreshToken => refreshToken.ReplacedByToken)
            .WithOne()
            .HasForeignKey<ApplicationUserRefreshToken>(e => e.ReplacedByTokenId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}