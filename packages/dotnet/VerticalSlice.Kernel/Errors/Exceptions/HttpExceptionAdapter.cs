using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;

namespace VerticalSlice.Kernel;

/// <summary>
/// Turns what ASP.NET and stray faults throw, outside any endpoint filter, into error values, so every response is the
/// same problem shape and none carries a stack trace, headers or the value that was sent. A request that can't be bound
/// (an ID not in the ID format) becomes <see cref="RequestErrors.Malformed"/>, a body that isn't JSON
/// <see cref="RequestErrors.UnsupportedMediaType"/>; anything else is logged and becomes
/// <see cref="ServerErrors.Unexpected"/>.
/// </summary>
/// <param name="logger">The logger for unexpected exceptions.</param>
public sealed partial class HttpExceptionAdapter(
        ILogger<HttpExceptionAdapter> logger
    ) : Microsoft.AspNetCore.Diagnostics.IExceptionHandler
{
    /// <inheritdoc/>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        Error error = exception switch
        {
            BadHttpRequestException { StatusCode: StatusCodes.Status400BadRequest } badRequest => new RequestErrors.Malformed(ParameterOf(badRequest)),
            BadHttpRequestException { StatusCode: StatusCodes.Status415UnsupportedMediaType } => new RequestErrors.UnsupportedMediaType(RequestContentTypes.For(httpContext.Request.Method)),
            _ => new ServerErrors.Unexpected(),
        };

        if (error is ServerErrors.Unexpected)
            logger.LogError(exception, "Unhandled exception.");

        await error.ToProblem().ExecuteAsync(httpContext);

        return true;
    }

    // ASP.NET's message is `Failed to bind parameter "TodoId Id" from "999999".`: keep the name, not the value.
    private static string? ParameterOf(BadHttpRequestException exception) =>
        BoundParameter().Match(exception.Message) is { Success: true } match
            ? char.ToLowerInvariant(match.Groups["name"].Value[0]) + match.Groups["name"].Value[1..]
            : null;

    [GeneratedRegex(@"parameter ""\S+ (?<name>\w+)""")]
    private static partial Regex BoundParameter();
}
