using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record OrganizationGetDTO : IReadDTO<Organization>
{
    public string ID { get; init; } = string.Empty;
    public string? CreatedByID { get; init; }
    public DateTime CreatedOn { get; init; }
    public string? LastUpdatedByID { get; init; }
    public DateTime? LastUpdatedOn { get; init; }
    public string Name { get; init; } = "";
    public string Slug { get; init; } = "";
    public string? Description { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public AddressGetDTO[] Addresses { get; init; } = [];
    public string? LogoUrl { get; init; }

    public void Mapping(Profile profile)
    {
        profile.CreateMap<Organization, OrganizationGetDTO>()
            .ForMember(dest => dest.Status, opt => opt.MapFrom(src => src.Status));
    }
}
