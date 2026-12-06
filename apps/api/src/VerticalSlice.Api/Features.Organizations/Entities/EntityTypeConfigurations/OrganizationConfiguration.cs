using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.Organizations.Entities.EntityConfigurations;

public sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder
            .HasKey(organization => organization.Id);
        
        builder
            .Property(organization => organization.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        // Core property settings
        builder
            .Property(organization => organization.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder
            .Property(organization => organization.Slug)
            .IsRequired()
            .HasMaxLength(50);

        builder
            .HasIndex(organization => organization.Slug)
            .IsUnique();

        builder
            .Property(organization => organization.Description)
            .HasMaxLength(500);

        builder
            .Property(organization => organization.Status)
            .IsRequired()
            .HasConversion<string>();

        builder
            .Property(organization => organization.WebsiteUrl)
            .HasMaxLength(200);

        builder
            .Property(organization => organization.ContactEmail)
            .HasMaxLength(100);

        builder
            .Property(organization => organization.ContactPhone)
            .HasMaxLength(20);

        builder
            .Property(organization => organization.LogoUrl)
            .HasMaxLength(200);

        // Owned Addresses
        builder
            .OwnsMany(
                organization => organization.Addresses, 
                navBuilder =>
                {
                    navBuilder
                        .HasKey(address => address.Id);

                    navBuilder
                        .Property(address => address.Id)
                        .ValueGeneratedOnAdd()
                        .UseIdentityColumn();

                    navBuilder
                        .WithOwner()
                        .HasForeignKey("OrganizationId");
                    
                    navBuilder
                        .Property(address => address.Street)
                        .IsRequired()
                        .HasMaxLength(200);

                    navBuilder
                        .Property(address => address.City)
                        .HasMaxLength(100);

                    navBuilder
                        .Property(address => address.State)
                        .HasMaxLength(100);

                    navBuilder
                        .Property(address => address.PostalCode)
                        .HasMaxLength(20);

                    navBuilder
                        .Property(address => address.Country)
                        .HasMaxLength(100);

                    navBuilder
                        .Property(address => address.Type)
                        .HasMaxLength(50);

                    navBuilder
                        .Property(address => address.IsPrimary)
                        .HasDefaultValue(false);

                    navBuilder.ToTable($"{nameof(Organization)}{nameof(Organization.Addresses)}");
                }
            );

        // Relationships
        builder.HasMany(o => o.Roles)
            .WithOne()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // OrganizationUser relationship is configured in OrganizationUserEntityTypeConfiguration
    }
}