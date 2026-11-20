using System.ComponentModel.DataAnnotations;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record RoleCreateDto
{
    [Required] public required string Name { get; init; }
    [Required] public required string Description { get; init; }
}

public sealed class RoleCreateDtoValidator
    : AbstractValidator<RoleCreateDto>
{
    public RoleCreateDtoValidator(ICurrentUserService currentUserService, IApplicationDbContext dbContext)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required")
            .MustAsync(async (name, cancellationToken) =>
            {
                return !await dbContext.GetQueryable<Role>()
                    .Where(role => role.Organization.Id == currentUserService.OrganizationId)
                    .Where(role => role.Name.ToLower() == name.ToLower())
                    .AnyAsync(cancellationToken);
            }).WithMessage("Role name must be unique");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Description is required");
    }
}
