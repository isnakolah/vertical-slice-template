// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

internal static class OrganizationsEndpoints
{
    public static WebApplication MapOrganizationsEndpoints(this WebApplication app)
    {
        app.MapPost(global::VerticalSlice.Api.Routes.Organizations.Create, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationCreateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationCreateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces<global::VerticalSlice.Api.Features.Organizations.DTOs.OrganizationGetDto>(StatusCodes.Status201Created)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("OrganizationCreateCommand")
            .WithTags("Organizations")
            .WithSummary("Create a new organization")
            .WithDescription("An optional brief summary describing the organization’s purpose or activities; trimmed and set to null if blank.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationCreateCommand>>()
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Organizations.CreateUser, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationUserCreateCommand, global::Microsoft.AspNetCore.Http.IResult> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationUserCreateCommand request) => pipeline.Send(request, global::System.Threading.CancellationToken.None))
            .Produces(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::Microsoft.AspNetCore.Mvc.ProblemDetails>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("OrganizationUserCreateCommand")
            .WithTags("Organizations")
            .WithSummary("Add a user to an organization")
            .WithDescription("Creates an association between the specified user and organization, including organization contact details.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationUserCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationUserCreateCommand>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Organizations.Commands.OrganizationUserCreateCommand>>()
            .RequireRateLimiting(global::VerticalSlice.Api.PasswordRateLimitedAttribute.PolicyName)
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Organizations.GetById, static ([FromServices] global::VerticalSlice.Api.IRequestPipeline<global::VerticalSlice.Api.Features.Organizations.Queries.GetOrganizationByIdQuery, global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Organizations.DTOs.OrganizationGetDto>> pipeline, [AsParameters] global::VerticalSlice.Api.Features.Organizations.Queries.GetOrganizationByIdQuery request, global::System.Threading.CancellationToken cancellationToken) => pipeline.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Organizations.DTOs.OrganizationGetDto>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Organizations.DTOs.OrganizationGetDto>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("GetOrganizationByIdQuery")
            .WithTags("Organizations")
            .WithSummary("Get organization by ID")
            .WithDescription("Retrieves the organization details for the specified ID.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .AddEndpointFilter<global::VerticalSlice.Api.RequestLoggingFilter<global::VerticalSlice.Api.Features.Organizations.Queries.GetOrganizationByIdQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.ValidationFilter<global::VerticalSlice.Api.Features.Organizations.Queries.GetOrganizationByIdQuery>>()
            .AddEndpointFilter<global::VerticalSlice.Api.FeatureGateFilter<global::VerticalSlice.Api.Features.Organizations.Queries.GetOrganizationByIdQuery>>()
            .RequireAuthorization();

        return app;
    }
}
