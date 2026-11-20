using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record PermissionUpdateRequestDto : IValidatable
{
    public string Description { get; init; } = "";
    public Dictionary<string, bool>? PermissionTypeToggles { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Description).NotEmpty();

        // The keys are the client's own text, so each unknown one is named in the message.
        foreach (var type in PermissionTypeToggles?.Keys ?? Enumerable.Empty<string>())
        {
            if (!Enum.TryParse<PermissionType>(type, ignoreCase: true, out var permissionType) || !Enum.IsDefined(permissionType))
                rules.Add(nameof(PermissionTypeToggles), $"'{type}' is not a supported permission type.");
        }
    }
}
