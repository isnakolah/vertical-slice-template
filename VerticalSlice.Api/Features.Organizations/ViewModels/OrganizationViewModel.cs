using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

// Every member maps by name: Status from the enum as a string, Addresses through AddressViewModel.
// See OrganizationViewModel.Mapping.cs.
public sealed partial record OrganizationViewModel : IViewModel<Organization>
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
    public AddressViewModel[] Addresses { get; init; } = [];
    public string? LogoUrl { get; init; }
}
