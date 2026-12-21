using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement;

/// <summary>
/// Every expected failure of a FeatureManagement operation, one sealed record each. An operation lists the ones it
/// can return in its <c>Outcome&lt;...&gt;</c>; the kind each derives from decides the HTTP status (see VerticalSlice.Kernel/Errors).
/// </summary>
public static class FeatureErrors
{
    private const string Prefix = "feature.";

    /// <summary>The feature behind the endpoint is switched off for the caller, their organization or everyone.</summary>
    /// <param name="Key">The feature's key, such as <c>todos.create</c>.</param>
    public sealed record Disabled(string Key)
        : ForbiddenError("feature.disabled", "Feature not enabled")
    {
        public override string Detail => $"The feature '{Key}' isn't enabled for you or your organization. Ask an admin of your organization to enable it.";
    }

    /// <summary>No feature has the ID. Deleted features are hidden too.</summary>
    public sealed record NotFound(FeatureId Id)
        : NotFoundError(Prefix + "not_found", "Feature not found")
    {
        public override string Detail => $"No feature with id '{Id}' exists. GET /api/v1/features/me lists the features there are.";
    }

    /// <summary>No endpoint declares the feature any more, so its state decides nothing until one declares it again.</summary>
    /// <param name="Id">The feature's ID.</param>
    /// <param name="Name">The feature's key, such as <c>todos.create</c>.</param>
    public sealed record Deprecated(FeatureId Id, string Name)
        : ConflictError(Prefix + "deprecated", "Feature deprecated")
    {
        public override string Detail => $"The feature '{Name}' is deprecated: no endpoint declares it, so its state would change nothing. It comes back with the state it has once an endpoint declares it again.";
    }

    /// <summary>
    /// The flag configuration couldn't be read from the database. Handled where it's found: the server keeps deciding from
    /// the snapshot it has, and tries again at its next poll. Never sent to a client.
    /// </summary>
    public sealed record ConfigurationUnavailable(Exception Cause)
        : UnavailableError(Prefix + "configuration_unavailable", "Feature configuration unavailable", Cause)
    {
        public override string Detail => "The feature flag configuration couldn't be read from the database.";
    }

    /// <summary>This server hasn't loaded the flags yet, so it isn't ready for traffic. Only /health/ready answers with it.</summary>
    public sealed record NotLoaded()
        : UnavailableError(Prefix + "not_loaded", "Feature flags not loaded")
    {
        public override string Detail => "This server hasn't loaded the feature flag configuration yet. It retries every few seconds; send traffic to another server meanwhile.";
    }
}
