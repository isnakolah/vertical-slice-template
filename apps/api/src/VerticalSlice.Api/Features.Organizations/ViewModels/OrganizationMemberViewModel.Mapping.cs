// Written by VerticalSlice.EndpointWriter from OrganizationMemberViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using VerticalSlice.Api.Features.Organizations.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;

namespace VerticalSlice.Api.Features.Organizations.ViewModels;

partial record OrganizationMemberViewModel
{
    /// <summary>Reads a <see cref="OrganizationUser"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<OrganizationUser, OrganizationMemberViewModel>> Projection =
        from => new OrganizationMemberViewModel
        {
            Id = StrongIds.Encode(from.Id),
            OrganizationId = StrongIds.Encode(from.OrganizationId),
            UserId = StrongIds.Encode(from.UserId),
            FirstName = from.User.FirstName,
            LastName = from.User.LastName,
            OrganizationEmail = from.OrganizationEmail,
            OrganizationPhone = from.OrganizationPhone,
            Status = from.Status.ToString(),
            CreatedAt = from.CreatedOn,
        };

    /// <summary>Maps a <see cref="OrganizationUser"/> already in memory. Navigations it reads must be loaded.</summary>
    public static OrganizationMemberViewModel From(OrganizationUser from) => new()
    {
        Id = StrongIds.Encode(from.Id),
        OrganizationId = StrongIds.Encode(from.OrganizationId),
        UserId = StrongIds.Encode(from.UserId),
        FirstName = from.User.FirstName,
        LastName = from.User.LastName,
        OrganizationEmail = from.OrganizationEmail,
        OrganizationPhone = from.OrganizationPhone,
        Status = from.Status.ToString(),
        CreatedAt = from.CreatedOn,
    };
}

public static class OrganizationMemberViewModelMappings
{
    extension(IQueryable<OrganizationUser> query)
    {
        /// <summary>Selects each row as a <see cref="OrganizationMemberViewModel"/>, in SQL.</summary>
        public IQueryable<OrganizationMemberViewModel> ProjectToOrganizationMemberViewModel() => query.Select(OrganizationMemberViewModel.Projection);
    }

    extension(OrganizationUser from)
    {
        /// <summary>Maps this <see cref="OrganizationUser"/> to a <see cref="OrganizationMemberViewModel"/> in memory.</summary>
        public OrganizationMemberViewModel ToOrganizationMemberViewModel() => OrganizationMemberViewModel.From(from);
    }
}
