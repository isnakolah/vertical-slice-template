// The cross-cutting steps every request may go through. To add one, write the class, constrain its type
// parameters (or add [AppliesWhenImplemented]) so it only applies where it should, and list it here.

// HTTP only. Order matters: validation runs before the feature gate, so invalid input is a 400 either way.
[assembly: EndpointFilters(
    typeof(RequestLoggingFilter<>),
    typeof(ValidationFilter<>),
    typeof(FluentValidationFilter<>),
    typeof(FeatureGateFilter<>))]

// Also run when one handler sends another request in-process.
[assembly: PipelineSteps(
    typeof(ValidationStep<,>),
    typeof(CachingStep<,>))]
