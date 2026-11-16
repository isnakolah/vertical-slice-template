using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.DTOs;

public sealed record AddressGetDTO : IReadDTO<Address>
{
    public string ID { get; init; } = string.Empty;
    public string Type { get; private init; } = "";
    public bool IsPrimary { get; private init; }
    public string Street { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string PostalCode { get; init; } = string.Empty;
    public string Country { get; init; } = string.Empty;

    public void Mapping(Profile profile)
    {
        profile.CreateMap<Address, AddressGetDTO>();
    }
}
