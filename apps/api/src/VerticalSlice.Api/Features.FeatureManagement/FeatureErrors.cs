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

    /// <summary>
    /// No feature is registered under the name being evaluated. Handled where it's found (the feature counts as off):
    /// never sent to a client.
    /// </summary>
    public sealed record NotRegistered(string Name)
        : NotFoundError(Prefix + "not_registered", "Feature not registered")
    {
        public override string Detail => $"No feature is registered under the name '{Name}'.";
    }
}
