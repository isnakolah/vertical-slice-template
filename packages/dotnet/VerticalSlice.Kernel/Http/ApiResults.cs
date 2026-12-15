using System.Reflection;
using Microsoft.AspNetCore.Http.Metadata;

namespace VerticalSlice.Kernel;

/// <summary>
/// The success results the endpoint writer sends a handler's value with. A resource goes out bare, as the body; a
/// version it carries (<see cref="IVersioned"/>) goes out as its <c>ETag</c>; a create also names the new resource in
/// <c>Location</c>. Handlers never call these: they return values, and the writer picks the result from the route.
/// </summary>
public static class ApiResults
{
    /// <summary>200 with the value as the body.</summary>
    /// <param name="value">The value to send.</param>
    public static ResourceResult<T> Ok<T>(T value) => new(StatusCodes.Status200OK, value, location: null);

    /// <summary>201 with the value as the body and <paramref name="location"/> in the <c>Location</c> header.</summary>
    /// <param name="location">The new resource's path, already escaped.</param>
    /// <param name="value">The new resource.</param>
    public static ResourceResult<T> Created<T>(string location, T value) => new(StatusCodes.Status201Created, value, location);
}

/// <summary>A resource sent bare with a status, its <c>ETag</c> when it's versioned, and a <c>Location</c> for a create.</summary>
public sealed class ResourceResult<T> : IResult, IStatusCodeHttpResult, IValueHttpResult, IValueHttpResult<T>, IContentTypeHttpResult, IEndpointMetadataProvider
{
    internal ResourceResult(int statusCode, T value, string? location)
    {
        StatusCode = statusCode;
        Value = value;
        Location = location;
    }

    /// <summary>Gets the HTTP status code.</summary>
    public int StatusCode { get; }

    int? IStatusCodeHttpResult.StatusCode => StatusCode;

    /// <summary>Gets the resource sent as the body.</summary>
    public T Value { get; }

    object? IValueHttpResult.Value => Value;

    /// <summary>Gets the <c>Location</c> header, or null if it isn't a create.</summary>
    public string? Location { get; }

    /// <summary>Gets the content type, always JSON.</summary>
    public string ContentType => "application/json";

    /// <summary>Writes the response, or a 304 if the client already has this version.</summary>
    /// <param name="httpContext">The request's context.</param>
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        HttpResponse response = httpContext.Response;

        if (Location is not null)
            response.Headers.Location = Location;

        if (Value is IVersioned versioned)
        {
            string etag = ETag.Of(versioned.Version);
            response.Headers.ETag = etag;

            // A client that already holds this version gets no body back.
            if (HttpMethods.IsGet(httpContext.Request.Method) && ETag.NoneMatchHits(httpContext.Request.Headers.IfNoneMatch, etag))
            {
                response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }
        }

        response.StatusCode = StatusCode;
        await response.WriteAsJsonAsync(Value, httpContext.RequestAborted);
    }

    // The writer documents each endpoint's success itself, from the route and the handler's Outcome.
    static void IEndpointMetadataProvider.PopulateMetadata(MethodInfo method, EndpointBuilder builder)
    {
    }
}
