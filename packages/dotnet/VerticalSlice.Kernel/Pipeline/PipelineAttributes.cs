namespace VerticalSlice.Kernel;

/// <summary>
/// Endpoint filters, as open generics with one type parameter for the request, that the endpoint writer
/// adds to every endpoint they apply to. They run in the order listed, inside <see cref="ExceptionHandlingFilter"/>.
/// </summary>
/// <param name="filters">The filters, first to run first: <c>typeof(ValidationFilter&lt;&gt;)</c>.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class EndpointFiltersAttribute(params Type[] filters) : Attribute
{
    /// <summary>The filters, in the order they run.</summary>
    public Type[] Filters { get; } = filters;
}

/// <summary>
/// <see cref="IPipelineStep{TRequest,TResponse}"/> implementations, as open generics, that the generator
/// wraps around every handler they apply to. The first listed is the outermost.
/// </summary>
/// <param name="steps">The steps, outermost first: <c>typeof(ValidationStep&lt;,&gt;)</c>.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class PipelineStepsAttribute(params Type[] steps) : Attribute
{
    /// <summary>The steps, outermost first.</summary>
    public Type[] Steps { get; } = steps;
}

/// <summary>
/// Applies a filter or step only to requests for which the project declares a concrete
/// implementation of <see cref="OpenGeneric"/> closed over the request, such as <c>IValidator&lt;TRequest&gt;</c>.
/// Combine it with generic constraints, which are also checked.
/// </summary>
/// <param name="openGeneric">The interface without its type argument: <c>typeof(ICacheKeyBuilder&lt;&gt;)</c>.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AppliesWhenImplementedAttribute(Type openGeneric) : Attribute
{
    /// <summary>The interface that must be implemented for the request.</summary>
    public Type OpenGeneric { get; } = openGeneric;
}

/// <summary>
/// The opposite: leaves out requests that implement <paramref name="marker"/>, and their OpenAPI operations with it.
/// </summary>
/// <param name="marker">The interface a request implements itself to be left out: <c>typeof(INotReplayableRequest)</c>.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class SkipsWhenImplementedAttribute(Type marker) : Attribute
{
    /// <summary>The interface that leaves a request out.</summary>
    public Type Marker { get; } = marker;
}

/// <summary>
/// Applies a filter or step only to requests that carry <paramref name="attribute"/>, such as the feature gate, which
/// wraps only requests with a <see cref="FeatureFlagAttribute"/>. The attribute must be on the request type itself.
/// </summary>
/// <param name="attribute">The attribute to look for: <c>typeof(FeatureFlagAttribute)</c>.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AppliesWhenAttributedAttribute(Type attribute) : Attribute
{
    /// <summary>The attribute a request must carry.</summary>
    public Type Attribute { get; } = attribute;
}

/// <summary>
/// Applies a filter or step only to requests with rules: ones that are <see cref="IValidatable"/>, or hold a
/// member (or a collection of them) that is, at any depth. The generator and endpoint writer share the check.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AppliesWhenValidatedAttribute : Attribute;

/// <summary>
/// Applies an endpoint filter only to endpoints with one of these methods, as ASP.NET names them in <c>Map{Method}</c>:
/// <c>"Get"</c>, <c>"Post"</c>, <c>"Put"</c>, <c>"Patch"</c> or <c>"Delete"</c>. The endpoint writer checks it, so a
/// filter's <see cref="FailsWithAttribute"/> errors are only documented where it runs.
/// </summary>
/// <param name="methods">The methods, written as above: <c>"Post", "Patch"</c>. Any other spelling matches nothing.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AppliesToMethodsAttribute(params string[] methods) : Attribute
{
    /// <summary>The methods the filter runs for.</summary>
    public IReadOnlyList<string> Methods { get; } = methods;
}
