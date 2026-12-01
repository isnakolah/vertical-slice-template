using System.Diagnostics.CodeAnalysis;

namespace VerticalSlice.Api;

public static class ApiResult
{
    public static ApiResponse<T> Ok<T>(T data, string message = "Request processed successfully.") where T : class
    {
        return new ApiResponse<T>(data, StatusCodes.Status200OK, true, message);
    }

    public static IResult Ok()
    {
        return TypedResults.Ok();
    }

    public static PaginatedApiResponse<T> Ok<T>(IEnumerable<T> data, string lastId, string nextId, int pageSize, string message = "Request processed successfully.") where T : class
    {
        return new PaginatedApiResponse<T>(data, lastId, nextId, pageSize, StatusCodes.Status200OK, true, message);
    }


    [SuppressMessage("StrongIds", "SGID100:Use strongly-typed IDs")]
    // TQuery names the route to the new resource: its endpoint is named after the request type. It's any request,
    // because a get-by-ID query may declare IHttpRequest<T> or be a plain record whose handler returns an Outcome.
    public static CreatedAtRoute<ApiResponse<TResponse>> CreatedAt<TQuery, TResponse>(Id id, TResponse data, string routeParameter = "id")
        where TQuery : class
        where TResponse : class
    {
        return TypedResults.CreatedAtRoute(
            routeName: typeof(TQuery).Name,
            routeValues: new RouteValueDictionary { [routeParameter] = id.ToString() },
            value: new ApiResponse<TResponse>(data, StatusCodes.Status201Created, true, "Entity created successfully")
        );
    }


    public static IResult NotFound()
    {
        return TypedResults.NotFound();
    }
    
    public static ApiResponse<TResponse> NotFound<TResponse>(string message = "Resource not found.") where TResponse : class
    {
        return new ApiResponse<TResponse>(null!, StatusCodes.Status404NotFound, false, message);
    }

    // No data to return, so this is the same shape a failed validation responds with.
    public static IResult BadRequest(string message)
    {
        return BadRequest<object>(message);
    }
    
    public static ApiResponse<TResponse> BadRequest<TResponse>(string message) where TResponse : class
    {
        return new ApiResponse<TResponse>(null!, StatusCodes.Status400BadRequest, false, message);
    }

    /// <summary>The 400 for a request that broke its rules. Sent by the validation filter, rarely needed in a handler.</summary>
    public static ApiResponse<object> ValidationFailed(ValidationErrors errors, string message = "One or more validation errors occurred.")
    {
        return new ApiResponse<object>(null!, StatusCodes.Status400BadRequest, false, message) { FieldErrors = errors };
    }

    /// <summary>
    /// A 409 for a rule only the database can check, such as a taken email. Report every clash at once:
    /// <code>
    /// var clashes = new Rules();
    /// if (emailTaken) clashes.Add(nameof(request.User.Email), "Email is already in use.");
    /// if (phoneTaken) clashes.Add(nameof(request.User.PhoneNumber), "Phone number is already in use.");
    /// if (!clashes.IsValid) return ApiResult.Conflict&lt;UserViewModel&gt;(clashes.Errors);
    /// </code>
    /// </summary>
    public static ApiResponse<TResponse> Conflict<TResponse>(ValidationErrors errors, string message = "The request conflicts with existing data.") where TResponse : class
    {
        return new ApiResponse<TResponse>(null!, StatusCodes.Status409Conflict, false, message) { FieldErrors = errors };
    }

    public static ApiResponse<TResponse> Conflict<TResponse>(string message) where TResponse : class
    {
        return new ApiResponse<TResponse>(null!, StatusCodes.Status409Conflict, false, message);
    }

    public static IResult Unauthorized()
    {
        return TypedResults.Unauthorized();
    }
    
    public static ApiResponse<TResponse> Unauthorized<TResponse>(string message) where TResponse : class
    {
        return new ApiResponse<TResponse>(null!, StatusCodes.Status401Unauthorized, false, message);
    }
    
    public static IResult Forbidden()
    {
        return TypedResults.Forbid();
    }
}