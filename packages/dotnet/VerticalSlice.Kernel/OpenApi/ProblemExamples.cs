using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Kernel;

/// <summary>An example of the problem an error type is sent as, made by the same code that sends it.</summary>
internal static class ProblemExamples
{
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    public static (string Code, string Title, JsonNode Body) Of(Type errorType)
    {
        ProblemDetails problem = Sample(errorType).ToProblemDetails();
        string code = (string)problem.Extensions[OutcomeHttpExtensions.CodeExtension]!;

        problem.Type = $"/problems/{code}";
        problem.Extensions["traceId"] = TraceId;

        // Sent as the Retry-After header, never in the body (ProblemDetailsConventions.Customize).
        problem.Extensions.Remove(OutcomeHttpExtensions.RetryAfterExtension);

        return (code, problem.Title!, JsonSerializer.SerializeToNode(problem, problem.GetType(), JsonSerializerOptions.Web)!);
    }

    private static Error Sample(Type errorType)
    {
        ConstructorInfo constructor = errorType.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();

        return (Error)constructor.Invoke(constructor.GetParameters().Select(ArgumentFor).ToArray());
    }

    // A value of each type errors carry. Exceptions never reach a client, so null does for those.
    private static object? ArgumentFor(ParameterInfo parameter) => parameter.ParameterType switch
    {
        Type type when type == typeof(ValidationErrors) => ValidationErrors.For("name", "Name is the field at fault, and this says what's wrong with it."),
        Type type when type == typeof(IReadOnlyList<string>) => new[] { "Name" },
        Type type when type == typeof(string) && parameter.Name == nameof(RequestErrors.UnsupportedMediaType.Expected) => RequestContentTypes.Json,
        Type type when type == typeof(string) && parameter.Name == "Key" => "todos.create",
        Type type when type == typeof(string) => "id",
        Type type when type.IsAssignableTo(typeof(IStronglyTypedId)) => TypeDescriptor.GetConverter(type).ConvertFromInvariantString(ContractExamples.Id),
        Type type when type.IsValueType => Activator.CreateInstance(type),
        _ => null,
    };
}
