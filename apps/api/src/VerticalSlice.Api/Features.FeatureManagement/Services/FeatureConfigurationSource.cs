using System.Collections.Frozen;
using System.Data.Common;
using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Enums;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>Where the snapshot loader reads the flag configuration from.</summary>
public interface IFeatureConfigurationSource
{
    /// <summary>Reads only the version token: one indexed row, read on every poll.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<Guid, FeatureErrors.ConfigurationUnavailable>> ReadVersionAsync(CancellationToken cancellationToken);

    /// <summary>Reads the whole configuration, labelled with the version token read before it.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<Outcome<FeatureSnapshot, FeatureErrors.ConfigurationUnavailable>> ReadSnapshotAsync(CancellationToken cancellationToken);
}

/// <summary>Reads the configuration through EF. The only place the flag store's failures become errors.</summary>
internal sealed class EfFeatureConfigurationSource(
        IApplicationDbContext dbContext
    ) : IFeatureConfigurationSource
{
    [ErrorAdapter]
    public async Task<Outcome<Guid, FeatureErrors.ConfigurationUnavailable>> ReadVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await ReadTokenAsync(cancellationToken);
        }
        catch (DbException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
        catch (TimeoutException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
        // EF's wrapper for a broken connection or a transient failure it detected.
        catch (InvalidOperationException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
    }

    [ErrorAdapter]
    public async Task<Outcome<FeatureSnapshot, FeatureErrors.ConfigurationUnavailable>> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        try
        {
            // The token first: a change committed while the rows are read then leaves a newer token than the label, so
            // the next poll reloads. Read after the rows, the label could claim a change the rows don't have.
            Guid version = await ReadTokenAsync(cancellationToken);

            FeatureRow[] features = await dbContext
                .GetQueryable<Feature>()
                .AsNoTracking()
                .Where(feature => !feature.IsDeprecated)
                .Select(feature => new FeatureRow(feature.Id, feature.Name, feature.IsEnabled, feature.IsKillSwitch))
                .ToArrayAsync(cancellationToken);

            OverrideRow[] overrides = await dbContext
                .GetQueryable<FeatureOverride>()
                .AsNoTracking()
                .Select(featureOverride => new OverrideRow(
                    featureOverride.Id,
                    featureOverride.FeatureId,
                    featureOverride.Scope,
                    featureOverride.OrganizationId,
                    featureOverride.UserId,
                    featureOverride.IsEnabled,
                    featureOverride.StartsOnUtc,
                    featureOverride.EndsOnUtc,
                    featureOverride.LastUpdatedOn ?? featureOverride.CreatedOn))
                .ToArrayAsync(cancellationToken);

            return Build(version, features, overrides);
        }
        catch (DbException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
        catch (TimeoutException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
        catch (InvalidOperationException exception)
        {
            return new FeatureErrors.ConfigurationUnavailable(exception);
        }
    }

    private async Task<Guid> ReadTokenAsync(CancellationToken cancellationToken)
    {
        Guid[] tokens = await dbContext
            .GetQueryable<FeatureConfigurationVersion>()
            .AsNoTracking()
            .Where(version => version.Id == FeatureConfigurationVersion.SingletonId)
            .Select(version => version.Token)
            .ToArrayAsync(cancellationToken);

        // A fresh in-memory database has no row until the first change writes one: nothing has changed before that.
        return tokens.Length == 0 ? Guid.Empty : tokens[0];
    }

    /// <summary>
    /// The snapshot of these rows. A target should have one override per feature, as the unique index makes sure; where
    /// a database from before the index has several, the latest saved wins, so the answer doesn't depend on row order.
    /// </summary>
    internal static FeatureSnapshot Build(Guid version, IEnumerable<FeatureRow> features, IEnumerable<OverrideRow> overrides)
    {
        ILookup<FeatureId, OverrideRow> overridesOf = overrides
            .OrderBy(row => row.SavedOn)
            .ThenBy(row => row.Id.Value)
            .ToLookup(row => row.FeatureId);

        Dictionary<string, FeatureRuleSet> rules = new(StringComparer.Ordinal);

        // Hosts starting together on one in-memory database can each register a name; the first row is the one kept.
        foreach (FeatureRow feature in features.OrderBy(row => row.Id.Value).DistinctBy(row => row.Name))
        {
            OverrideRow[] own = overridesOf[feature.Id].ToArray();
            OverrideRow[] system = own.Where(row => row.Scope == FeatureScope.System).ToArray();

            rules[feature.Name] = new FeatureRuleSet(
                feature.IsEnabled,
                feature.IsKillSwitch,
                system.Length > 0 ? RuleOf(system[^1]) : null,
                Latest(own.Where(row => row.Scope == FeatureScope.Organization && row.OrganizationId is not null), row => row.OrganizationId!.Value),
                Latest(own.Where(row => row.Scope == FeatureScope.User && row.UserId is not null), row => row.UserId!.Value));
        }

        return new FeatureSnapshot(version, rules.ToFrozenDictionary(StringComparer.Ordinal));
    }

    // Rows arrive oldest first, so the last for each target is the latest.
    private static FrozenDictionary<TKey, OverrideRule> Latest<TKey>(IEnumerable<OverrideRow> rows, Func<OverrideRow, TKey> targetOf)
        where TKey : notnull =>
        rows.GroupBy(targetOf).ToFrozenDictionary(group => group.Key, group => RuleOf(group.Last()));

    private static OverrideRule RuleOf(OverrideRow row) => new(row.IsEnabled, row.StartsOnUtc, row.EndsOnUtc);

    internal sealed record FeatureRow(FeatureId Id, string Name, bool IsEnabled, bool IsKillSwitch);

    internal sealed record OverrideRow(
        FeatureOverrideId Id,
        FeatureId FeatureId,
        FeatureScope Scope,
        OrganizationId? OrganizationId,
        ApplicationUserId? UserId,
        bool? IsEnabled,
        DateTime? StartsOnUtc,
        DateTime? EndsOnUtc,
        DateTime SavedOn);
}
