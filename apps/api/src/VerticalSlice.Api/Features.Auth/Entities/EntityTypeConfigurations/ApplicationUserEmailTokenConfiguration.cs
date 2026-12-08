using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.UserManagement.Entities.EntityTypeConfigurations;

public sealed class ApplicationUserEmailTokenConfiguration : IEntityTypeConfiguration<ApplicationUserEmailToken>
{
    public void Configure(EntityTypeBuilder<ApplicationUserEmailToken> builder)
    {
        builder
            .HasKey(token => token.Id);

        builder.Property(token => token.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder.Property(token => token.Purpose)
            .IsRequired();

        builder.Property(token => token.TokenHash)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(token => token.ExpiresAt)
            .IsRequired();

        builder.Property(token => token.UsedAt)
            .IsRequired(false);

        builder.Property(token => token.CreatedOn)
            .IsRequired();

        builder.Property(token => token.LastUpdatedOn)
            .IsRequired(false);

        builder.Property(token => token.DeletedOn)
            .IsRequired(false);

        builder.Property(token => token.IsDeleted)
            .IsRequired();

        // Redeeming finds a token by its hash.
        builder.HasIndex(token => token.TokenHash)
            .IsUnique();

        // Sending a new one sets aside the user's open tokens for the same purpose.
        builder.HasIndex(token => new { token.UserId, token.Purpose, token.UsedAt });

        builder.HasOne(token => token.User)
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
