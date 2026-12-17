// Written by VerticalSlice.EndpointWriter from UserViewModel.cs
// before each build. Don't edit this file: change the view model's members or its Mapping rules, or write
// Projection or From in the view model yourself, and this file leaves that member out.
#nullable enable

using System.Text.Json.Serialization;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.UserManagement.ViewModels;

partial record UserViewModel
{
    /// <summary>Reads a <see cref="ApplicationUser"/> as this view model in SQL. Nested view models are inlined.</summary>
    public static readonly System.Linq.Expressions.Expression<Func<ApplicationUser, UserViewModel>> Projection =
        from => new UserViewModel
        {
            Id = StrongIds.Encode(from.Id),
            FirstName = from.FirstName,
            LastName = from.LastName,
            Email = from.Email,
            EmailVerified = from.IsEmailVerified,
            PhoneNumber = from.PhoneNumber,
            Active = from.IsActive,
            Role = from.Roles
                .OrderBy(userRole => userRole.CreatedOn)
                .Select(userRole => userRole.Role.Name)
                .FirstOrDefault() ?? string.Empty,
            RoleId = StrongIds.Encode(from.Roles
                .OrderBy(userRole => userRole.CreatedOn)
                .Select(userRole => (Entities.RoleId?)userRole.RoleId)
                .FirstOrDefault()) ?? string.Empty,
            CreatedAt = from.CreatedOn,
            UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
            Version = from.Version,
        };

    /// <summary>Maps a <see cref="ApplicationUser"/> already in memory. Navigations it reads must be loaded.</summary>
    public static UserViewModel From(ApplicationUser from) => new()
    {
        Id = StrongIds.Encode(from.Id),
        FirstName = from.FirstName,
        LastName = from.LastName,
        Email = from.Email,
        EmailVerified = from.IsEmailVerified,
        PhoneNumber = from.PhoneNumber,
        Active = from.IsActive,
        Role = from.Roles
            .OrderBy(userRole => userRole.CreatedOn)
            .Select(userRole => userRole.Role.Name)
            .FirstOrDefault() ?? string.Empty,
        RoleId = StrongIds.Encode(from.Roles
            .OrderBy(userRole => userRole.CreatedOn)
            .Select(userRole => (Entities.RoleId?)userRole.RoleId)
            .FirstOrDefault()) ?? string.Empty,
        CreatedAt = from.CreatedOn,
        UpdatedAt = from.LastUpdatedOn ?? from.CreatedOn,
        Version = from.Version,
    };
}

public static class UserViewModelMappings
{
    extension(IQueryable<ApplicationUser> query)
    {
        /// <summary>Selects each row as a <see cref="UserViewModel"/>, in SQL.</summary>
        public IQueryable<UserViewModel> ProjectToUserViewModel() => query.Select(UserViewModel.Projection);
    }

    extension(ApplicationUser from)
    {
        /// <summary>Maps this <see cref="ApplicationUser"/> to a <see cref="UserViewModel"/> in memory.</summary>
        public UserViewModel ToUserViewModel() => UserViewModel.From(from);
    }
}
