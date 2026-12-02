using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

// The rest map by name. See AddressViewModel.Mapping.cs.
public sealed partial record AddressViewModel : IViewModel<Address>
{
    public string Id { get; init; } = string.Empty;
    [Example("Office")]
    public string Type { get; init; } = "";
    public bool Primary { get; init; }
    [Example("1 Main Street")]
    public string Street { get; init; } = string.Empty;
    [Example("Springfield")]
    public string City { get; init; } = string.Empty;
    [Example("IL")]
    public string State { get; init; } = string.Empty;
    [Example("62701")]
    public string PostalCode { get; init; } = string.Empty;
    [Example("US")]
    public string Country { get; init; } = string.Empty;

    Mapping<Address, AddressViewModel> Mapping => from => new()
    {
        Primary = from.IsPrimary,
    };
}
