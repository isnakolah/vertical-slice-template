using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record PermissionUpdateRequestDTO
{
    public string Description { get; init; } = "";
    public Dictionary<string, bool>? PermissionTypeToggles { get; init; }
}

public sealed class PermissionUpdateRequestDTOValidator
    : AbstractValidator<PermissionUpdateRequestDTO>
{
    public PermissionUpdateRequestDTOValidator()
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