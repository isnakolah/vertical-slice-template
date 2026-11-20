// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

internal static class UserManagementEndpoints
{
    public static WebApplication MapUserManagementEndpoints(this WebApplication app)
    {
        app.MapPost(global::VerticalSlice.Api.Routes.Users.Register, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserCreateCommand, global::Microsoft.AspNetCore.Http.HttpResults.CreatedAtRoute<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserCreateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("SoloUserCreateCommand")
            .WithTags("UserManagement")
            .WithSummary("Register a new user account")
            .WithDescription("Accepts a UserCreateRequestDTO, creates an ApplicationUser with its own Organization and SoloUser role, persists both entities, and returns the created user's ID, full name, email, and assigned role.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserCreateCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName);

        app.MapPut(global::VerticalSlice.Api.Routes.Users.Update, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserUpdateCommand, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserUpdateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("SoloUserUpdateCommand")
            .WithTags("UserManagement")
            .WithSummary("Solo User Update")
            .WithDescription("Updates the specified user's profile information")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserUpdateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserUpdateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.SoloUserUpdateCommand>>()
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Users.Activate, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Commands.UserActivateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Commands.UserActivateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserActivateCommand")
            .WithTags("UserManagement")
            .WithSummary("Activate a user account")
            .WithDescription("Accepts a user ID as a route parameter, finds and activates the corresponding user in the database, and returns an OK result.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.UserActivateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.UserActivateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.UserActivateCommand>>()
            .RequireAuthorization();

        app.MapDelete(global::VerticalSlice.Api.Routes.Users.Delete, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Commands.UserDeleteCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Commands.UserDeleteCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::Microsoft.AspNetCore.Mvc.ProblemDetails>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserDeleteCommand")
            .WithTags("UserManagement")
            .WithSummary("Delete a user account")
            .WithDescription("Accepts a user ID as a route parameter, deletes the corresponding user from the database, and returns an OK result.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.UserDeleteCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Commands.UserDeleteCommand>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Users.PermissionTypes, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Queries.PermissionTypesQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IEnumerable<string>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Queries.PermissionTypesQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IEnumerable<string>>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("PermissionTypesQuery")
            .WithTags("UserManagement")
            .WithSummary("Get all permission types")
            .WithDescription("Retrieves a list of all permission type names defined in the PermissionType enum.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.PermissionTypesQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.PermissionTypesQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Users.GetById, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetByIdQuery, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetByIdQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserGetByIdQuery")
            .WithTags("UserManagement")
            .WithSummary("Get a user by ID")
            .WithDescription("Retrieves the user with the specified ID and returns a UserGetDTO representation.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetByIdQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetByIdQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Users.GetCurrent, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetCurrentQuery, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetCurrentQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserGetCurrentQuery")
            .WithTags("UserManagement")
            .WithSummary("Get the current authenticated user")
            .WithDescription("Retrieves the profile of the currently authenticated user based on their authentication token.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetCurrentQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetCurrentQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Users.List, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetListQuery, global::VerticalSlice.Api.PaginatedApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetListQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.PaginatedApiResponse<global::VerticalSlice.Api.Features.UserManagement.DTOs.UserGetDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserGetListQuery")
            .WithTags("UserManagement")
            .WithSummary("Retrieve a paginated list of users")
            .WithDescription("Returns a sortable, paginated collection of users. Supports optional filters: active status, a search term matching the start of a first name, last name or email, and cursor-based pagination via LastId and PageSize.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetListQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetListQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Users.GetPermissions, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetPermissionsQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.Features.UserManagement.DTOs.PermissionGetDto>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetPermissionsQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.Features.UserManagement.DTOs.PermissionGetDto>>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("UserGetPermissionsQuery")
            .WithTags("UserManagement")
            .WithSummary("Get permissions for a user")
            .WithDescription("Retrieves the list of permissions assigned to the specified user.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetPermissionsQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetPermissionsQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.UserManagement.Queries.UserGetPermissionsQuery>>()
            .RequireAuthorization();

        return app;
    }
}
