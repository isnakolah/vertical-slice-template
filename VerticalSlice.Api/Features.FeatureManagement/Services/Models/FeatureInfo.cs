namespace VerticalSlice.Api.Features.FeatureManagement.Services.Models;

public sealed record FeatureInfo(
    Type RequestType,
    string Key,
    string? Group,
    bool EnabledByDefault,
    string? Description = null
);