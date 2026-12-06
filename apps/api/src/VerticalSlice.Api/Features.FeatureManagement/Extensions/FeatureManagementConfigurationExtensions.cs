using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.FeatureManagement.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

public static class FeatureManagementConfigurationExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddFeatureManagementConfiguration()
        {
            services.AddSingleton<IFeatureRegistry, FeatureRegistry>();
            
            services.AddScoped<IFeatureEvaluator, FeatureEvaluator>();

            return services;
        }
    }

    extension(WebApplication builder)
    {
        public async Task UseFeatureManagementConfiguration()
        {
            using IServiceScope scope = builder.Services.CreateScope();

            IApplicationDbContext dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            IFeatureRegistry featureRegistry = scope.ServiceProvider.GetRequiredService<IFeatureRegistry>();

            // SQL Server enforces unique names, but the in-memory provider doesn't: hosts starting together
            // on a shared in-memory database, as the tests do, can both insert the same feature.
            Dictionary<string, Feature> existingFeatures = (
                await dbContext
                    .GetQueryable<Feature>()
                    .IgnoreQueryFilters([QueryFilters.SoftDelete])
                    .ToArrayAsync()
            ).DistinctBy(f => f.Name).ToDictionary(f => f.Name, f => f);

            StageRegisteredFeatures(dbContext, existingFeatures, featureRegistry.All);

            SaveErrors? saveError = await dbContext.SaveChangesOrErrorAsync(CancellationToken.None);

            if (saveError != null)
            {
                Error error = saveError switch
                {
                    PersistenceErrors.Duplicate duplicate => duplicate,
                    PersistenceErrors.ReferenceMissing referenceMissing => referenceMissing,
                    PersistenceErrors.Changed changed => changed,
                    PersistenceErrors.SaveFailed saveFailed => saveFailed,
                };

                // Another instance starting at the same time registered the same features first, and SQL Server's
                // unique index on the name refused this copy: the features are there, which is all this needs.
                if (error is PersistenceErrors.Duplicate)
                {
                    scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
                        .CreateLogger(nameof(FeatureManagementConfigurationExtensions))
                        .LogInformation("Another instance registered the features first: {ErrorCode}", error.Code);

                    return;
                }

                // Startup, not a request: without their rows every gated endpoint answers 403, so the app doesn't start.
                throw new InvalidOperationException($"The feature registry couldn't be saved ({error.Code}).", (error as PersistenceErrors.SaveFailed)?.Cause);
            }
        }
    }

    /// <summary>
    /// Adds a row for each registered feature that has none, enabled or not as its <c>[FeatureMetadata]</c> says, and
    /// brings the group and description of those that have one up to date. Their enabled state is the admins' and is
    /// left alone. Saves nothing.
    /// </summary>
    public static void StageRegisteredFeatures(
        IApplicationDbContext dbContext,
        IReadOnlyDictionary<string, Feature> existingFeatures,
        IEnumerable<FeatureInfo> registered)
    {
        foreach (FeatureInfo feature in registered)
        {
            string group = feature.Group ?? string.Empty;

            if (!existingFeatures.TryGetValue(feature.Key, out Feature? existing))
            {
                dbContext.Add(Feature.Create(group: group, name: feature.Key, description: feature.Description, isEnabled: feature.EnabledByDefault));

                continue;
            }

            if (!string.Equals(existing.Group, group, StringComparison.Ordinal))
            {
                existing.Update(group: group);
            }

            // A description taken off the attribute leaves the stored one: Update can't clear it, and nothing needs it to.
            if (feature.Description is not null && !string.Equals(existing.Description, feature.Description, StringComparison.Ordinal))
            {
                existing.Update(description: feature.Description);
            }
        }
    }
}