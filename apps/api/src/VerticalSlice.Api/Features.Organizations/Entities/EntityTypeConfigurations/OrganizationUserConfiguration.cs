using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.Organizations.Entities.EntityConfigurations;

public sealed class OrganizationUserConfiguration : IEntityTypeConfiguration<OrganizationUser>
{
    public void Configure(EntityTypeBuilder<OrganizationUser> builder)
    {
        builder.HasKey(orgUser => orgUser.Id);
        
        builder.Property(orgUser => orgUser.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder
            .HasOne(o => o.User)
            .WithMany()                                
            .HasForeignKey(o => o.UserId)
            .OnDelete(DeleteBehavior.Cascade); 

        builder
            .HasOne(orgUser => orgUser.Organization)
            .WithMany(org => org.OrganizationUsers)
            .HasForeignKey(orgUser => orgUser.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // One membership per user and organization: every path that adds one adds a new user or a new organization.
        // The tenant filter and the access checks ask whether a user is a live member, or an admin, of an organization:
        // the included columns answer that without reading the row. Its leading UserId also serves the foreign key.
        builder
            .HasIndex(orgUser => new { orgUser.UserId, orgUser.OrganizationId })
            .IsUnique()
            .IncludeProperties(orgUser => new { orgUser.Status, orgUser.IsDeleted, orgUser.IsAdmin });
    }
}