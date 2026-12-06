// Written by VerticalSlice.Api.EndpointWriter from OrganizationViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using VerticalSlice.Api.Features.Organizations.Enums;
using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

partial record OrganizationViewModel
{
    /// <summary>Reads a <see cref="Organization"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Organization, OrganizationViewModel>> Projection =
        from => new OrganizationViewModel
        {
            Id = (string)from.Id,
            CreatedById = from.CreatedById == null ? null : (string)from.CreatedById.GetValueOrDefault(),
            CreatedAt = from.CreatedOn,
            LastUpdatedById = from.LastUpdatedById == null ? null : (string)from.LastUpdatedById.GetValueOrDefault(),
            UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
            Name = from.Name,
            Slug = from.Slug,
            Description = from.Description,
            Status = from.Status.ToString(),
            WebsiteUrl = from.WebsiteUrl,
            ContactEmail = from.ContactEmail,
            ContactPhone = from.ContactPhone,
            Addresses = from.Addresses.Select(address => new AddressViewModel
            {
                Id = (string)address.Id,
                Type = address.Type,
                Primary = address.IsPrimary,
                Street = address.Street,
                City = address.City,
                State = address.State,
                PostalCode = address.PostalCode,
                Country = address.Country,
            }).ToArray(),
            LogoUrl = from.LogoUrl,
            Version = from.Version,
        };

    /// <summary>Maps a <see cref="Organization"/> already in memory. Navigations it reads must be loaded.</summary>
    public static OrganizationViewModel From(Organization from) => new()
    {
        Id = (string)from.Id,
        CreatedById = from.CreatedById == null ? null : (string)from.CreatedById.GetValueOrDefault(),
        CreatedAt = from.CreatedOn,
        LastUpdatedById = from.LastUpdatedById == null ? null : (string)from.LastUpdatedById.GetValueOrDefault(),
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
        Name = from.Name,
        Slug = from.Slug,
        Description = from.Description,
        Status = from.Status.ToString(),
        WebsiteUrl = from.WebsiteUrl,
        ContactEmail = from.ContactEmail,
        ContactPhone = from.ContactPhone,
        Addresses = from.Addresses.Select(address => global::VerticalSlice.Api.Features.Organizations.ViewModels.AddressViewModel.From(address)).ToArray(),
        LogoUrl = from.LogoUrl,
        Version = from.Version,
    };
}

public static class OrganizationViewModelMappings
{
    extension(IQueryable<Organization> query)
    {
        /// <summary>Selects each row as a <see cref="OrganizationViewModel"/>, in SQL.</summary>
        public IQueryable<OrganizationViewModel> ProjectToOrganizationViewModel() => query.Select(OrganizationViewModel.Projection);
    }

    extension(Organization from)
    {
        /// <summary>Maps this <see cref="Organization"/> to a <see cref="OrganizationViewModel"/> in memory.</summary>
        public OrganizationViewModel ToOrganizationViewModel() => OrganizationViewModel.From(from);
    }
}
