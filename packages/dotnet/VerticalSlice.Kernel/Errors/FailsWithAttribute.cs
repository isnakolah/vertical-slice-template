namespace VerticalSlice.Kernel;

/// <summary>
/// The errors an endpoint filter can answer with instead of calling the handler, such as the feature gate's
/// <c>FeatureErrors.Disabled</c>. The endpoint writer passes them to <c>ProducesErrors</c>, so every endpoint the filter
/// wraps documents them with their codes, next to the errors its handler's <c>Outcome</c> lists.
/// </summary>
/// <param name="errors">The error types, such as <c>typeof(FeatureErrors.Disabled)</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FailsWithAttribute(params Type[] errors) : Attribute
{
    /// <summary>Gets the error types.</summary>
    public IReadOnlyList<Type> Errors { get; } = errors;
}
