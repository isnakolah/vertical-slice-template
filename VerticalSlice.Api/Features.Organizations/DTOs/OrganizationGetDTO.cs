using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record OrganizationGetDto : IReadDto<Organization>
{
    public string Id { get; init; } = string.Empty;
    public string? CreatedById { get; init; }
    public DateTime CreatedOn { get; init; }
    public string? LastUpdatedById { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public string Name { get; init; } = "";
    public string Slug { get; init; } = "";
    public string? Description { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public AddressGetDto[] Addresses { get; init; } = [];
    public string? LogoUrl { get; init; }

    public void Mapping(Profile profile)
    {
        profile.CreateMap<Organization, OrganizationGetDto>()
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => src.Status));
    }
}
