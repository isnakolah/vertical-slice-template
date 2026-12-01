namespace VerticalSlice.Api;

/// <summary>
/// The names of the query filters every query gets, so one can be turned off on its own:
/// <code>dbContext.GetQueryable&lt;Organization&gt;().IgnoreQueryFilters([QueryFilters.Tenant])</code>
/// Don't call <c>IgnoreQueryFilters()</c> without names: it turns off all of them, tenant scoping included.
/// </summary>
/// <remarks>
/// Each filter is defined in its own file beside this one. They're part of the model, which EF builds once and
/// caches, so a filter reads the signed-in user from the <see cref="ApplicationDbContext"/> running the query,
/// never from a value captured when the model was built. Grep for <c>IgnoreQueryFilters</c> to review every
/// query that reads across tenants or sees deleted rows.k
/// </remarks>
public static class QueryFilters
{
    /// <summary>Hides rows marked deleted. See <see cref="SoftDeleteQueryFilter"/>.</summary>
    public const string SoftDelete = "SoftDelete";

    /// <summary>Hides organizations, and rows of organizations, the signed-in user isn't an active member of. See <see cref="TenantQueryFilter"/>.</summary>
    public const string Tenant = "Tenant";
}
