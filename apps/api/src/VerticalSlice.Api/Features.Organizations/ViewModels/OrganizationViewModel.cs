using VerticalSlice.Api.Features.Organizations.Enums;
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
    /// <summary>When it last changed: when it was created, until its first change.</summary>
    public DateTime UpdatedAt { get; init; }
    [Example("Acme")]
    public string Name { get; init; } = "";
    [Example("acme")]
    public string Slug { get; init; } = "";
    public string? Description { get; init; }
    [ValuesOf(typeof(OrganizationStatus))]
    public string Status { get; init; } = string.Empty;
    [Example("https://acme.example")]
    public string? WebsiteUrl { get; init; }
    [Example("hello@acme.example")]
    public string? ContactEmail { get; init; }
    [Example("+1 (555) 010-0300")]
    public string? ContactPhone { get; init; }
    public AddressViewModel[] Addresses { get; init; } = [];
    [Example("https://acme.example/logo.png")]
    public string? LogoUrl { get; init; }

    [JsonIgnore]
    public long Version { get; init; }

    Mapping<Organization, OrganizationViewModel> Mapping => from => new()
    {
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
    };
}
