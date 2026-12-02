using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

// Status maps from the enum as a string, Addresses through AddressViewModel. See OrganizationViewModel.Mapping.cs.
/// <summary>An organization as clients see it. Its <see cref="Version"/> is sent as the <c>ETag</c> header, not in the body.</summary>
public sealed partial record OrganizationViewModel : IViewModel<Organization>, IVersioned
{
    public string Id { get; init; } = string.Empty;
    public string? CreatedById { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? LastUpdatedById { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public string Name { get; init; } = "";
    public string Slug { get; init; } = "";
    public string? Description { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public string? ContactEmail { get; init; }
    public string? ContactPhone { get; init; }
    public AddressViewModel[] Addresses { get; init; } = [];
    public string? LogoUrl { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    Mapping<Organization, OrganizationViewModel> Mapping => from => new()
    {
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn,
    };
}
