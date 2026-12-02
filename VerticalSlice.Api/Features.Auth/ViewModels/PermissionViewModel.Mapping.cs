// Written by VerticalSlice.Api.EndpointWriter from PermissionViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.Auth.ViewModels;

partial record PermissionViewModel
{
    /// <summary>Reads a <see cref="Permission"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<Permission, PermissionViewModel>> Projection =
        from => new PermissionViewModel
        {
            Id = from.Id,
            CreatedAt = from.CreatedOn,
            UpdatedAt = from.LastUpdatedOn,
            DeletedAt = from.DeletedOn,
            Name = from.Name,
            Description = from.Description,
            IsActive = from.IsActive,
            Version = from.Version,
        };

    /// <summary>Maps a <see cref="Permission"/> already in memory. Navigations it reads must be loaded.</summary>
    public static PermissionViewModel From(Permission from) => new()
    {
        Id = from.Id,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn,
        DeletedAt = from.DeletedOn,
        Name = from.Name,
        Description = from.Description,
        IsActive = from.IsActive,
        Version = from.Version,
    };
}

public static class PermissionViewModelMappings
{
    extension(IQueryable<Permission> query)
    {
        /// <summary>Selects each row as a <see cref="PermissionViewModel"/>, in SQL.</summary>
        public IQueryable<PermissionViewModel> ProjectToPermissionViewModel() => query.Select(PermissionViewModel.Projection);
    }

    extension(Permission from)
    {
        /// <summary>Maps this <see cref="Permission"/> to a <see cref="PermissionViewModel"/> in memory.</summary>
        public PermissionViewModel ToPermissionViewModel() => PermissionViewModel.From(from);
    }
}
