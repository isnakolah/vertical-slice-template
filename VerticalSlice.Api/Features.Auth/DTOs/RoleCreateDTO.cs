using System.ComponentModel.DataAnnotations;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record RoleCreateDTO
{
    [Required] public required string Name { get; init; }
    [Required] public required string Description { get; init; }
}

public sealed class RoleCreateDTOValidator
    : AbstractValidator<RoleCreateDTO>
{
    public RoleCreateDTOValidator(ICurrentUserService currentUserService, IApplicationDbContext dbContext)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required")
            .MustAsync(async (name, cancellationToken) =>
            {
                return !await dbContext.GetQueryable<Role>()
                    .Where(role => role.Organization.ID == currentUserService.OrganizationID)
                    .Where(role => role.Name.ToLower() == name.ToLower())
                    .AnyAsync(cancellationToken);
            }).WithMessage("Role name must be unique");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Description is required");
    }
}
