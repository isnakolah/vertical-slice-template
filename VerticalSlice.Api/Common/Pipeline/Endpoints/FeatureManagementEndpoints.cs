// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

internal static class FeatureManagementEndpoints
{
    public static WebApplication MapFeatureManagementEndpoints(this WebApplication app)
    {
        app.MapPut(global::VerticalSlice.Api.Routes.Features.ToggleKillSwitch, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Commands.FeatureKillSwitchCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Commands.FeatureKillSwitchCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<string>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::Microsoft.AspNetCore.Mvc.ProblemDetails>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("FeatureKillSwitchCommand")
            .WithTags("FeatureManagement")
            .WithSummary("Globally toggles a feature's enabled state.")
            .WithDescription("Enables or disables a feature across the entire system. Optionally propagates the new state to all overrides when ForceOverridesState is true.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.FeatureKillSwitchCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.FeatureKillSwitchCommand>>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Features.ToggleOrganization, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleOrganizationFeatureCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleOrganizationFeatureCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<string>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::Microsoft.AspNetCore.Mvc.ProblemDetails>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("ToggleOrganizationFeatureCommand")
            .WithTags("FeatureManagement")
            .WithSummary("Toggles a feature for a specific organization.")
            .WithDescription("Sets the organization's override state for the feature to enabled or disabled. Does not affect user-level overrides or the system default.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleOrganizationFeatureCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleOrganizationFeatureCommand>>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Features.ToggleUser, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleUserFeatureCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleUserFeatureCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<string>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::Microsoft.AspNetCore.Mvc.ProblemDetails>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("ToggleUserFeatureCommand")
            .WithTags("FeatureManagement")
            .WithSummary("Toggles a feature for a specific user.")
            .WithDescription("Sets the user's override state for the feature to enabled or disabled. Does not affect organization-level overrides or the system default.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleUserFeatureCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Commands.ToggleUserFeatureCommand>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Features.GetCurrentOrganization, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentOrganizationFeaturesQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentOrganizationFeaturesQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetCurrentOrganizationFeaturesQuery")
            .WithTags("FeatureManagement")
            .WithSummary("Retrieves all feature flags for the current organization.")
            .WithDescription("Fetches the current organization's features grouped by category, showing their enabled states and configuration details. Useful for determining active feature sets in the organization's context.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentOrganizationFeaturesQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentOrganizationFeaturesQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Features.GetCurrentUser, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentUserFeaturesQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentUserFeaturesQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetCurrentUserFeaturesQuery")
            .WithTags("FeatureManagement")
            .WithSummary("Get current user's active features.")
            .WithDescription("Returns enabled, in-date feature overrides for the logged-in user, grouped by feature name.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentUserFeaturesQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetCurrentUserFeaturesQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Features.GetOrganization, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetOrganizationFeaturesQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetOrganizationFeaturesQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetOrganizationFeaturesQuery")
            .WithTags("FeatureManagement")
            .WithSummary("Retrieve an organization's active feature set for the current user.")
            .WithDescription("Fetches all currently active and enabled feature overrides associated with the specified organization and logged-in user. The results are grouped by feature category for easier consumption by clients.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetOrganizationFeaturesQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetOrganizationFeaturesQuery>>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Features.GetUser, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery, global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::System.Collections.Generic.IDictionary<string, global::System.Collections.Generic.IEnumerable<global::VerticalSlice.Api.DTOs.FeatureGetDto>>>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetUserFeaturesQuery")
            .WithTags("FeatureManagement")
            .WithSummary("Get user's with id active features.")
            .WithDescription("Returns enabled, in-date feature overrides for the user's id, grouped by feature name.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery>>()
            .RequireAuthorization();

        return app;
    }
}
