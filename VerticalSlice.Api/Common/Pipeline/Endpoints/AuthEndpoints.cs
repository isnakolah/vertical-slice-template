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
        app.MapPost(global::VerticalSlice.Api.Routes.Users.LoginWithEmail, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("LoginWithEmailCommand")
            .WithTags("Auth")
            .WithSummary("Authenticates a user via email and password, returning auth and refresh tokens alongside user details.")
            .WithDescription("Processes a LoginRequestDTO and returns an AuthResponseDTO containing a JWT, refresh token (with expiry), and mapped user information.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithEmailCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName);

        app.MapPost(global::VerticalSlice.Api.Routes.Users.LoginWithProvider, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("LoginWithProviderCommand")
            .WithTags("Auth")
            .WithSummary("Authenticate a user via an external provider")
            .WithDescription("Accepts an OAuthProvider as a route parameter, initiates the external provider login flow, and returns a LoginResponseDTO with authentication tokens on success.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.LoginWithProviderCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName);

        app.MapPost(global::VerticalSlice.Api.Routes.Users.Logout, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.LogoutCurrentUserCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.LogoutCurrentUserCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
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
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.LogoutCurrentUserCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.LogoutCurrentUserCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.ActivatePermission, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.PermissionActivateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionActivateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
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
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionActivateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionActivateCommand>>()
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Users.CreatePermission, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.PermissionGetDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionCreateCommand")
            .WithTags("Auth")
            .WithSummary("Create a new permission")
            .WithDescription("Creates a permission with its name, description, optional role assignment, and specified permission types.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionCreateCommand>>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.DeactivatePermission, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.PermissionDeactivateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionDeactivateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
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
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionDeactivateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionDeactivateCommand>>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.UpdatePermission, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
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
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.PermissionUpdateCommand>>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Users.RefreshAccessToken, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Auth.DTOs.LoginResponseDto>>(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("RefreshAccessTokenCommand")
            .WithTags("Auth")
            .WithSummary("Refresh JWT and refresh token")
            .WithDescription("Redeems a valid refresh token (internal or OAuth provider) to issue a new access token and rotated refresh token.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.RefreshAccessTokenCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Users.CreateRole, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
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
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Auth.Commands.RoleCreateCommand>>()
            .RequireAuthorization();

        return app;
    }
}
