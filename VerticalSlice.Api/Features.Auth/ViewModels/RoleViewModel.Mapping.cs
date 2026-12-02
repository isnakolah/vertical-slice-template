// Written by VerticalSlice.Api.EndpointWriter from RoleViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.ViewModels;

partial record RoleViewModel
{
    /// <summary>Reads a <see cref="Role"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Role, RoleViewModel>> Projection =
        from => new RoleViewModel
        {
            Id = from.Id,
            Name = from.Name,
            Description = from.Description,
            Active = from.IsActive,
            CreatedAt = from.CreatedOn,
            UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
            Version = from.Version,
        };

    /// <summary>Maps a <see cref="Role"/> already in memory. Navigations it reads must be loaded.</summary>
    public static RoleViewModel From(Role from) => new()
    {
        Id = from.Id,
        Name = from.Name,
        Description = from.Description,
        Active = from.IsActive,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
        Version = from.Version,
    };
}

public static class RoleViewModelMappings
{
    extension(IQueryable<Role> query)
    {
        /// <summary>Selects each row as a <see cref="RoleViewModel"/>, in SQL.</summary>
        public IQueryable<RoleViewModel> ProjectToRoleViewModel() => query.Select(RoleViewModel.Projection);
    }

    extension(Role from)
    {
        /// <summary>Maps this <see cref="Role"/> to a <see cref="RoleViewModel"/> in memory.</summary>
        public RoleViewModel ToRoleViewModel() => RoleViewModel.From(from);
    }
}
