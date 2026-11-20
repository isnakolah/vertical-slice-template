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
    }
}