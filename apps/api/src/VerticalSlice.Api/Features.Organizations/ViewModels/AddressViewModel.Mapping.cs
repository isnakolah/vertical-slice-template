// Written by VerticalSlice.EndpointWriter from AddressViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

partial record AddressViewModel
{
    /// <summary>Reads a <see cref="Address"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Address, AddressViewModel>> Projection =
        from => new AddressViewModel
        {
            Id = StrongIds.Encode(from.Id),
            Type = from.Type,
            Primary = from.IsPrimary,
            Street = from.Street,
            City = from.City,
            State = from.State,
            PostalCode = from.PostalCode,
            Country = from.Country,
        };

    /// <summary>Maps a <see cref="Address"/> already in memory. Navigations it reads must be loaded.</summary>
    public static AddressViewModel From(Address from) => new()
    {
        Id = StrongIds.Encode(from.Id),
        Type = from.Type,
        Primary = from.IsPrimary,
        Street = from.Street,
        City = from.City,
        State = from.State,
        PostalCode = from.PostalCode,
        Country = from.Country,
    };
}

public static class AddressViewModelMappings
{
    extension(IQueryable<Address> query)
    {
        /// <summary>Selects each row as a <see cref="AddressViewModel"/>, in SQL.</summary>
        public IQueryable<AddressViewModel> ProjectToAddressViewModel() => query.Select(AddressViewModel.Projection);
    }

    extension(Address from)
    {
        /// <summary>Maps this <see cref="Address"/> to a <see cref="AddressViewModel"/> in memory.</summary>
        public AddressViewModel ToAddressViewModel() => AddressViewModel.From(from);
    }
}
