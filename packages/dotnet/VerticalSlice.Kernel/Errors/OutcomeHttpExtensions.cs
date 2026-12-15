using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Kernel;

/// <summary>
/// Maps <see cref="Error"/> to RFC 9457 problem details, outcomes to typed results, and an outcome's error list
/// to the endpoint's documented responses. The endpoint writer calls these for every request that declares an
/// <c>Outcome&lt;...&gt;</c> response.
/// </summary>
public static class OutcomeHttpExtensions
{
    /// <summary>The problem details member that carries <see cref="Error.Code"/>.</summary>
    public const string CodeExtension = "code";

    /// <summary>
    /// Carries an <see cref="IHasRetryAfter"/> error's wait, in seconds, from <see cref="ToProblemDetails"/> to
    /// <see cref="ProblemDetailsConventions.Customize"/>, which moves it to the <c>Retry-After</c> header: never sent in
    /// the body.
    /// </summary>
    internal const string RetryAfterExtension = "__retryAfter";

    private const string ProblemContentType = "application/problem+json";

    extension(Error error)
    {
        /// <summary>Gets the HTTP status for an error kind. The single source of truth for statuses.</summary>
        // No discard arm: adding an error kind must fail the build here until it gets a status. Test only the type,
        // never a field: StatusCodeOf calls this on an uninitialized instance.
        public int ToStatusCode() =>
            error switch
            {
                ValidationError => StatusCodes.Status400BadRequest,
                UnauthorizedError => StatusCodes.Status401Unauthorized,
                ForbiddenError => StatusCodes.Status403Forbidden,
                NotFoundError => StatusCodes.Status404NotFound,
                ConflictError => StatusCodes.Status409Conflict,
                PreconditionFailedError => StatusCodes.Status412PreconditionFailed,
                UnsupportedMediaTypeError => StatusCodes.Status415UnsupportedMediaType,
                UnprocessableError => StatusCodes.Status422UnprocessableEntity,
                TooManyRequestsError => StatusCodes.Status429TooManyRequests,
                UnavailableError => StatusCodes.Status503ServiceUnavailable,
                UnexpectedError => StatusCodes.Status500InternalServerError,
            };
    }

    /// <summary>A wait as <c>Retry-After</c> sends it: whole seconds, rounded up, at least 1.</summary>
    /// <param name="wait">The time to wait.</param>
    public static int RetryAfterSeconds(TimeSpan wait) => Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));

    /// <summary>
    /// Gets the HTTP status for an error type without an instance, for documentation. It reuses
    /// <see cref="ToStatusCode"/> on an uninitialized instance, so statuses stay defined in one place.
    /// </summary>
    /// <param name="errorType">The concrete error type, such as <c>typeof(TodoErrors.NotFound)</c>.</param>
    public static int StatusCodeOf(Type errorType)
    {
        ArgumentNullException.ThrowIfNull(errorType);

        if (!errorType.IsAssignableTo(typeof(Error)) || errorType.IsAbstract)
            throw new ArgumentException($"'{errorType}' is not a concrete error type.", nameof(errorType));

        return ((Error)RuntimeHelpers.GetUninitializedObject(errorType)).ToStatusCode();
    }

    extension(Error error)
    {
        /// <summary>
        /// Converts the error to problem details (RFC 9457). An error naming fields (an <see cref="IHasFieldErrors"/>, or a
        /// <see cref="ValidationError"/> with a field) becomes <see cref="HttpValidationProblemDetails"/> with them in
        /// <c>errors</c>. <c>title</c> is the error's message, which is fixed per error type, <c>detail</c> what happened
        /// this time and how to fix it, and <c>code</c> the stable machine key. An <see cref="UnexpectedError"/> is sent as
        /// <see cref="ServerErrors.Unexpected"/>, whichever one it is. <c>type</c> (a URI per code) and <c>traceId</c> (equal to the <c>Request-Id</c> header) are filled
        /// in by the problem details service, from <see cref="ProblemDetailsConventions"/>.
        /// </summary>
        public ProblemDetails ToProblemDetails()
        {
            ArgumentNullException.ThrowIfNull(error);

            if (error is UnexpectedError and not ServerErrors.Unexpected)
                return new ServerErrors.Unexpected().ToProblemDetails();

            // Not a switch over Error: which kind it is doesn't matter here, only whether it names fields.
            IReadOnlyDictionary<string, string[]>? fields =
                error is IHasFieldErrors withFields ? withFields.FieldErrors.ByField
                : error is ValidationError { Field: { } field } ? new Dictionary<string, string[]> { [field] = [error.Detail] }
                : null;

            ProblemDetails problem = fields is null
                ? new ProblemDetails()
                : new HttpValidationProblemDetails(fields.ToDictionary(pair => pair.Key, pair => pair.Value));

            problem.Status = error.ToStatusCode();
            problem.Title = error.Message;
            problem.Detail = error.Detail;
            problem.Extensions[CodeExtension] = error.Code;

            if (error is IHasRetryAfter withRetryAfter)
                problem.Extensions[RetryAfterExtension] = RetryAfterSeconds(withRetryAfter.RetryAfter);

            return problem;
        }

        /// <summary>Converts the error to an <c>application/problem+json</c> response.</summary>
        public ProblemHttpResult ToProblem() => TypedResults.Problem(error.ToProblemDetails());
    }

    extension<T>(IOutcome<T> outcome)
        where T : notnull
    {
        /// <summary>Converts any outcome to a typed result: <paramref name="onSuccess"/>'s, or the error's problem details.</summary>
        /// <param name="onSuccess">A function to create the success response, such as <c>value => ApiResults.Ok(value)</c>.</param>
        public Results<TSuccess, ProblemHttpResult> ToHttpResult<TSuccess>(Func<T, TSuccess> onSuccess)
            where TSuccess : IResult =>
            outcome.Match<T, Results<TSuccess, ProblemHttpResult>>(value => onSuccess(value), error => error.ToProblem());
    }

    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        /// Documents one problem response per status the outcome's errors map to, described by the errors that
        /// produce it (<c>TodoErrors.NotFound</c>). It reads the same type list the compiler checks the handler
        /// against, so the documentation can't drift from the code.
        /// </summary>
        /// <param name="filterErrors">The errors the endpoint's filters can answer with, from their <see cref="FailsWithAttribute"/>.</param>
        public RouteHandlerBuilder ProducesErrors<TOutcome>(params Type[] filterErrors)
            where TOutcome : IOutcome
        {
            ArgumentNullException.ThrowIfNull(builder);

            foreach ((int status, Type[]? errors) in ErrorResponsesOf(typeof(TOutcome), filterErrors))
            {
                Type body = errors.Any(HasFieldErrors)
                    ? typeof(HttpValidationProblemDetails)
                    : typeof(ProblemDetails);

                string description = string.Join(", ", errors.Select(NameOf));
                string[] codes = errors.Select(CodeOf).Distinct().ToArray();

                // ApiExplorer keeps the status, body and content type, but not the description, for minimal APIs:
                // ErrorResponsesOperationFilter puts that back from ErrorResponseMetadata.
                builder.WithMetadata(
                    new ProducesResponseTypeMetadata(status, body, [ProblemContentType]) { Description = description },
                    new ErrorResponseMetadata(status, description, codes, body == typeof(HttpValidationProblemDetails)) { Errors = errors });
            }

            return builder;
        }
    }

    /// <summary>The outcome's error types, grouped by the status each maps to, in status order.</summary>
    /// <param name="outcomeType">The outcome type, such as <c>typeof(Outcome&lt;Todo, TodoErrors.NotFound&gt;)</c>.</param>
    /// <param name="filterErrors">The error types the endpoint's filters add.</param>
    public static IReadOnlyList<(int Status, Type[] Errors)> ErrorResponsesOf(Type outcomeType, params Type[] filterErrors)
    {
        ArgumentNullException.ThrowIfNull(outcomeType);

        if (!outcomeType.IsGenericType || !outcomeType.IsAssignableTo(typeof(IOutcome)))
            throw new ArgumentException($"'{outcomeType}' is not an Outcome<T, TError...>.", nameof(outcomeType));

        // Any request can fault, and every fault is answered with ServerErrors.Unexpected: listed so the 500 is exact too.
        return outcomeType.GetGenericArguments()
            .Skip(1)
            .Concat(filterErrors ?? [])
            .Append(typeof(ServerErrors.Unexpected))
            .Distinct()
            .GroupBy(StatusCodeOf)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key, group.ToArray()))
            .ToArray();
    }

    // Documented with an `errors` map: a validation error (which has one when it names its field) or an error
    // that names its fields.
    private static bool HasFieldErrors(Type error) =>
        error.IsAssignableTo(typeof(ValidationError)) || error.IsAssignableTo(typeof(IHasFieldErrors));

    /// <summary>
    /// The code an error type always sends, such as <c>todo.not_found</c>, read from an instance built with default
    /// arguments: an error's code is fixed by its type, never by what it carries. Every 500 sends the same one.
    /// </summary>
    /// <param name="errorType">The concrete error type, such as <c>typeof(TodoErrors.NotFound)</c>.</param>
    public static string CodeOf(Type errorType)
    {
        ArgumentNullException.ThrowIfNull(errorType);

        if (errorType.IsAssignableTo(typeof(UnexpectedError)))
            return new ServerErrors.Unexpected().Code;

        System.Reflection.ConstructorInfo constructor = errorType.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object?[] defaults = constructor.GetParameters()
            .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
            .ToArray();

        return ((Error)constructor.Invoke(defaults)).Code;
    }

    // TodoErrors.NotFound: the container shows which feature the error belongs to.
    private static string NameOf(Type error) =>
        error.DeclaringType is { } container ? $"{container.Name}.{error.Name}" : error.Name;
}

/// <summary>
/// Which errors an endpoint answers a status with, such as <c>TodoErrors.NotFound</c> for 404, the codes they send
/// and whether the body carries an <c>errors</c> map. ErrorResponsesOperationFilter turns it into the OpenAPI response.
/// </summary>
/// <param name="StatusCode">The status these errors share, such as 404.</param>
/// <param name="Description">Their names, such as <c>TodoErrors.NotFound</c>, joined with commas.</param>
/// <param name="Codes">The codes they send, such as <c>todo.not_found</c>, each once.</param>
/// <param name="HasFieldErrors">Whether any of them can name the fields at fault, in the body's <c>errors</c>.</param>
public sealed record ErrorResponseMetadata(int StatusCode, string Description, IReadOnlyList<string> Codes, bool HasFieldErrors)
{
    /// <summary>The error types themselves, for the examples: one problem for each.</summary>
    public IReadOnlyList<Type> Errors { get; init; } = [];
}
