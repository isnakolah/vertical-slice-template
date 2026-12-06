using VerticalSlice.Api.Features.UserManagement.Enums;

namespace VerticalSlice.Api.Features.UserManagement.DTOs;

public sealed record PermissionUpdateRequestDTO : IValidatable
{
    public string Description { get; init; } = "";
    /// <summary>Which permission types to turn on or off, by name.</summary>
    [Example]
    public Dictionary<string, bool>? PermissionTypeToggles { get; init; }

    public void Validate(Rules rules)
    {
        rules.For(Description).NotEmpty();

        // The keys are the client's own text, so each unknown one is named in the message.
        foreach (string type in PermissionTypeToggles?.Keys ?? Enumerable.Empty<string>())
        {
            if (!Enum.TryParse<PermissionType>(type, ignoreCase: true, out PermissionType permissionType) || !Enum.IsDefined(permissionType))
                rules.Add(nameof(PermissionTypeToggles), $"'{type}' is not a supported permission type.");
        }
    }
}

/// <summary>The JSON Merge Patch body for a permission: only the members sent change. The description can't be cleared.</summary>
public sealed record PermissionPatchRequestDTO : IValidatable
{
    public Optional<string> Description { get; init; }

    public void Validate(Rules rules)
    {
        if (Description.IsSet)
            rules.For(Description.Value, path: nameof(Description)).NotEmpty();
    }
}
