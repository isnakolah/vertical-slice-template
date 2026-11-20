using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record PermissionUpdateRequestDto
{
    public string Description { get; init; } = "";
    public Dictionary<string, bool>? PermissionTypeToggles { get; init; }
}

public sealed class PermissionUpdateRequestDtoValidator
    : AbstractValidator<PermissionUpdateRequestDto>
{
    public PermissionUpdateRequestDtoValidator()
    {
        RuleFor(dto => dto.Description)
            .NotEmpty().WithMessage("Description is required");

        When(dto => dto.PermissionTypeToggles != null && dto.PermissionTypeToggles.Count != 0, () =>
        {
            RuleForEach(dto => dto.PermissionTypeToggles)
                .Must(kv => Enum.TryParse<PermissionType>(kv.Key, true, out var permissionType) && Enum.IsDefined(permissionType))
                .WithMessage("'{PropertyKey}' is not a supported permission type");
        });
    }
}