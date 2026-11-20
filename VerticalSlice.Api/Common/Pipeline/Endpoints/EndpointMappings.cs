// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: change the
// route attribute on the request type or what its handler returns instead.
#nullable enable
#pragma warning disable CS0612, CS0618, ASPDEPR002

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

/// <summary>Maps every request type marked with a route attribute to its endpoint.</summary>
public static class GeneratedEndpointMappings
{
    public static WebApplication MapEndpoints(this WebApplication app)
    {
        app.MapAuthEndpoints();
        app.MapFeatureManagementEndpoints();
        app.MapOrganizationsEndpoints();
        app.MapTodosEndpoints();
        app.MapUserManagementEndpoints();

        return app;
    }
}
