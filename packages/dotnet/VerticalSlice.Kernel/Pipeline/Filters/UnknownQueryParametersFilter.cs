using System.Reflection;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Kernel;

/// <summary>
/// Answers 400 <see cref="RequestErrors.Invalid"/> for a GET whose query string names a parameter the request
/// doesn't take, such as <c>?completd=true</c>. Ignoring it would quietly return an unfiltered list.
/// </summary>
[AppliesToMethods("Get")]
[FailsWith(typeof(RequestErrors.Invalid))]
public sealed class UnknownQueryParametersFilter<TRequest> : IEndpointFilter
    where TRequest : class
{
    // The names the request binds from the query: each member's own name, or the one its [FromQuery] gives it.
    private static readonly HashSet<string> Known = KnownNames();

    /// <inheritdoc/>
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        IQueryCollection query = context.HttpContext.Request.Query;

        if (query.Count == 0 || query.Keys.All(Known.Contains))
            return next(context);

        Dictionary<string, string[]> unknown = query.Keys
            .Where(key => !Known.Contains(key))
            .Order(StringComparer.Ordinal)
            .ToDictionary(key => key, key => new[] { $"'{key}' isn't a parameter of this endpoint. Check the spelling, or leave it out." });

        return ValueTask.FromResult<object?>(new RequestErrors.Invalid(new ValidationErrors(unknown)).ToProblem());
    }

    private static HashSet<string> KnownNames()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ParameterInfo parameter in typeof(TRequest).GetConstructors().SelectMany(constructor => constructor.GetParameters()))
            names.Add(parameter.GetCustomAttribute<FromQueryAttribute>()?.Name ?? parameter.Name!);

        foreach (PropertyInfo property in typeof(TRequest).GetProperties())
            names.Add(property.GetCustomAttribute<FromQueryAttribute>()?.Name ?? property.Name);

        return names;
    }
}
