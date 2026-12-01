using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

// Every member maps by name, so there's no Mapping. See AddressViewModel.Mapping.cs.
public sealed partial record AddressViewModel : IViewModel<Address>
{
    public string Id { get; init; } = string.Empty;
    public string Type { get; init; } = "";
    public bool IsPrimary { get; init; }
    public string Street { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string PostalCode { get; init; } = string.Empty;
    public string Country { get; init; } = string.Empty;
}
