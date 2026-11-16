// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

internal static class TodosEndpoints
{
    public static WebApplication MapTodosEndpoints(this WebApplication app)
    {
        app.MapPut(global::VerticalSlice.Api.Routes.Todos.Complete, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Commands.TodoCompleteCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoCompleteCommand")
            .WithTags("Todos")
            .WithSummary("Complete a todo")
            .WithDescription("Marks a todo in one of the current user's organizations as completed.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPost(global::VerticalSlice.Api.Routes.Todos.Create, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Commands.TodoCreateCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoCreateCommand")
            .WithTags("Todos")
            .WithSummary("Create a todo")
            .WithDescription("Creates a todo in the current user's organization and returns it.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapDelete(global::VerticalSlice.Api.Routes.Todos.Delete, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Commands.TodoDeleteCommand request) => await mediator.Send(request))
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoDeleteCommand")
            .WithTags("Todos")
            .WithSummary("Delete a todo")
            .WithDescription("Soft-deletes a todo in one of the current user's organizations.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapPut(global::VerticalSlice.Api.Routes.Todos.Update, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Commands.TodoUpdateCommand request) => await mediator.Send(request))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status200OK)
            .Produces<global::VerticalSlice.Api.ApiResponse<object>>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoUpdateCommand")
            .WithTags("Todos")
            .WithSummary("Update a todo")
            .WithDescription("Replaces the title and notes of a todo in one of the current user's organizations.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Todos.GetById, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Queries.TodoGetByIdQuery request, global::System.Threading.CancellationToken cancellationToken) => await mediator.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<global::VerticalSlice.Api.ApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoGetByIdQuery")
            .WithTags("Todos")
            .WithSummary("Get a todo by ID")
            .WithDescription("Returns a todo from one of the current user's organizations.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        app.MapGet(global::VerticalSlice.Api.Routes.Todos.List, static async ([FromServices] global::MediatR.IMediator mediator, [AsParameters] global::VerticalSlice.Api.Features.Todos.Queries.TodoGetListQuery request, global::System.Threading.CancellationToken cancellationToken) => await mediator.Send(request, cancellationToken))
            .Produces<global::VerticalSlice.Api.PaginatedApiResponse<global::VerticalSlice.Api.Features.Todos.DTOs.TodoGetDTO>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithName("TodoGetListQuery")
            .WithTags("Todos")
            .WithSummary("List todos")
            .WithDescription("Returns a sortable, cursor-paginated list of todos in the current user's organizations. Optionally filters by completion status and a search term matching the start of the title.")
            .WithOpenApi()
            .AddEndpointFilter<ExceptionHandlingFilter>()
            .RequireAuthorization();

        return app;
    }
}
