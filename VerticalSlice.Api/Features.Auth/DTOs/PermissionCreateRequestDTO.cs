using VerticalSlice.Api.Features.UserManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Enums;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record PermissionCreateRequestDTO
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required RoleID? RoleId { get; init; }
    public required string[] PermissionTypes { get; init; }
}

public sealed class PermissionCreateRequestDTOValidator
    : AbstractValidator<PermissionCreateRequestDTO>
{
    public PermissionCreateRequestDTOValidator(ApplicationDbContext dbContext)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
                
        RuleFor(dto => dto.Name)
            .NotEmpty().WithMessage("Name is required")
            .MustAsync(async (name, cancellationToken) =>
            {
                var normalizedName = name.ToLowerInvariant().Trim();
                return !await dbContext
                    .GetQueryable<Permission>()
                    .AnyAsync(permission => permission.Name.ToLower().Trim() == normalizedName, cancellationToken);
            }).WithMessage("A permission with the name '{PropertyValue}' already exists");

        RuleFor(dto => dto.Description)
            .NotEmpty().WithMessage("Description is required");

        RuleFor(dto => dto.PermissionTypes)
            .NotEmpty().WithMessage("At least one permission type must be specified")
            .DependentRules(() =>
            {
                RuleForEach(dto => dto.PermissionTypes)
                    .Must(type => Enum.TryParse<PermissionType>(type, true, out _))
                    .WithMessage("'{PropertyValue}' is not a valid permission type");
            });
    }
}