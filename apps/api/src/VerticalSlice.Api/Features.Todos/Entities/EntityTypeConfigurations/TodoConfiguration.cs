using VerticalSlice.Api.Features.Organizations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace VerticalSlice.Api.Features.Todos.Entities.EntityTypeConfigurations;

public sealed class TodoConfiguration : IEntityTypeConfiguration<Todo>
{
    public void Configure(EntityTypeBuilder<Todo> builder)
    {
        builder.HasKey(todo => todo.Id);

        builder.Property(todo => todo.Id)
            .ValueGeneratedOnAdd()
            .UseIdentityColumn();

        builder.Property(todo => todo.Title)
            .IsRequired()
            .HasMaxLength(TodoLimits.TitleMaxLength);

        builder.Property(todo => todo.Notes)
            .HasMaxLength(TodoLimits.NotesMaxLength);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(todo => todo.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // Matches the default list order (newest first, scoped to one organization).
        builder.HasIndex(todo => new { OrganizationID = todo.OrganizationId, todo.CreatedOn });
    }
}

public static class TodoLimits
{
    public const int TitleMaxLength = 200;
    public const int NotesMaxLength = 2000;
}
