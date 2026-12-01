namespace VerticalSlice.Api;

/// <summary>Requests that can't be handled as sent: they break their rules, or can't be read at all.</summary>
public static class RequestErrors
{
    /// <summary>The request breaks its rules (<see cref="IValidatable"/>); every field at fault is named.</summary>
    public sealed record Invalid(ValidationErrors FieldErrors)
        : ValidationError("request.invalid", "One or more validation errors occurred."), IHasFieldErrors;

    /// <summary>
    /// A value couldn't be read into its type, such as an ID that isn't in the ID format. Reported by
    /// <see cref="HttpExceptionAdapter"/> from ASP.NET's binding failure, without echoing what was sent.
    /// </summary>
    /// <param name="Field">The parameter that couldn't be read, when ASP.NET says which.</param>
    public sealed record Malformed(string? Field)
        : ValidationError("request.malformed", "A value in the request isn't in the expected format.", Field);
}
