using VerticalSlice.Api.Features.FeatureManagement.Entities;

namespace VerticalSlice.Api.DTOs;

public sealed record FeatureGetDTO : IReadDTO<FeatureOverride>
{
    public string FeatureID { get; init; } = string.Empty;
    public string FeatureOverrideID { get; init; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Scope { get; init; } = string.Empty;
    public string UserID { get; init; } = string.Empty;

    public void Mapping(Profile profile)
    {
        profile.CreateMap<FeatureOverride, FeatureGetDTO>()
            .ForMember(dto => dto.FeatureID,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.FeatureID))
            .ForMember(dto => dto.FeatureOverrideID,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.ID))
            .ForMember(dto => dto.Group,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Group))
            .ForMember(dto => dto.Name,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Name))
            .ForMember(dto => dto.Description,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Feature.Description))
            .ForMember(dto => dto.Scope,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.Scope.ToString()))
            .ForMember(dto => dto.UserID,
                memberOptions => memberOptions.MapFrom(featureOverride => featureOverride.UserID));

    }
}
