using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

// The rest map by name. See AddressViewModel.Mapping.cs.
public sealed partial record AddressViewModel : IViewModel<Address>
{
    public string Id { get; init; } = string.Empty;
    public string Type { get; init; } = "";
    public bool Primary { get; init; }
    public string Street { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string PostalCode { get; init; } = string.Empty;
    public string Country { get; init; } = string.Empty;

    Mapping<Address, AddressViewModel> Mapping => from => new()
    {
        Primary = from.IsPrimary,
    };
}
