using VerticalSlice.Api.Features.FeatureManagement.Entities;

namespace VerticalSlice.Api.DTOs;

public sealed record FeatureGetDto : IReadDto<FeatureOverride>
{
    public string FeatureId { get; init; } = string.Empty;
    public string FeatureOverrideId { get; init; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Scope { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;

    public void Mapping(Profile profile)
    {
        profile.CreateMap<FeatureOverride, FeatureGetDto>()
            .ForMember(dto => dto.FeatureId,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.FeatureId))
            .ForMember(dto => dto.FeatureOverrideId,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Id))
            .ForMember(dto => dto.Group,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Group))
            .ForMember(dto => dto.Name,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Name))
            .ForMember(dto => dto.Description,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Description))
            .ForMember(dto => dto.Scope,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Scope.ToString()))
            .ForMember(dto => dto.UserId,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.UserId));

    }
}
