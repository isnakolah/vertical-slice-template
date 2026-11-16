// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

internal static class AuthEndpoints
{
    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost(global::VerticalSlice.Api.Routes.Users.LoginWithEmail, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("LoginWithEmailCommand")
            .WithTags("Auth")
            .WithSummary("Authenticates a user via email and password, returning auth and refresh tokens alongside user details.")
            .WithDescription("Processes a LoginRequestDTO and returns an AuthResponseDTO containing a JWT, refresh token (with expiry), and mapped user information.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName);

        app.MapPost(global::VerticalSlice.Api.Routes.Users.LoginWithProvider, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("LoginWithProviderCommand")
            .WithTags("Auth")
            .WithSummary("Authenticate a user via an external provider")
            .WithDescription("Accepts an OAuthProvider as a route parameter, initiates the external provider login flow, and returns a LoginResponseDTO with authentication tokens on success.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName);

        app.MapPost(global::VerticalSlice.Api.Routes.Users.Logout, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LogoutCurrentUserCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("LogoutCurrentUserCommand")
            .WithTags("Auth")
            .WithSummary("Log out the current user")
            .WithDescription("Revokes all of the current user's refresh tokens. Access tokens already issued keep working until they expire.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.ActivatePermission, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionActivateCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionActivateCommand")
            .WithTags("Auth")
            .WithSummary("Activate an existing permission")
            .WithDescription("Activates the permission with the specified ID.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Users.CreatePermission, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.PermissionGetDTO>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionCreateCommand")
            .WithTags("Auth")
            .WithSummary("Create a new permission")
            .WithDescription("Creates a permission with its name, description, optional role assignment, and specified permission types.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.DeactivatePermission, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionDeactivateCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionDeactivateCommand")
            .WithTags("Auth")
            .WithSummary("Deactivate an existing permission")
            .WithDescription("Deactivates the permission with the specified ID.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.UpdatePermission, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionUpdateCommand")
            .WithTags("Auth")
            .WithSummary("Update an existing permission")
            .WithDescription("Updates a permission’s description and toggles the specified permission type flag.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.RefreshAccessToken, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDTO>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("RefreshAccessTokenCommand")
            .WithTags("Auth")
            .WithSummary("Refresh JWT and refresh token")
            .WithDescription("Redeems a valid refresh token (internal or OAuth provider) to issue a new access token and rotated refresh token.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Users.CreateRole, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("RoleCreateCommand")
            .WithTags("Auth")
            .WithSummary("Create a new role within the current user's organization")
            .WithDescription("Accepts a RoleCreateDTO containing the role name and description, retrieves the organization from the current user context, and persists a new Role entity.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        return app;
    }
}
