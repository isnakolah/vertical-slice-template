// The cross-cutting steps every request may go through. To add one, write the class, constrain its type
// parameters (or add [AppliesWhenImplemented]) so it only applies where it should, and list it here.

// HTTP only. Order matters: who may send the request comes before what's in it, so someone who may not learns nothing
// about its rules; an unknown query parameter and invalid input are a 400 before the feature gate is asked,
// and idempotency runs innermost, so a request that fails validation isn't stored against its key.
[assembly: EndpointFilters(
    typeof(RequestLoggingFilter<>),
    typeof(SystemAdminFilter<>),
    typeof(SelfOrAdminFilter<>),
    typeof(UnknownQueryParametersFilter<>),
    typeof(ValidationFilter<>),
    typeof(FeatureGateFilter<>),
    typeof(IdempotencyFilter<>))]

// Also run when one handler sends another request in-process.
[assembly: PipelineSteps(
    typeof(ServerErrorLoggingStep<,>),
    typeof(ValidationStep<,>),
    typeof(CachingStep<,>))]
