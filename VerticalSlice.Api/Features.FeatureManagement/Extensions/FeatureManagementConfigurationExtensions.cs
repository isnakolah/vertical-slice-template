using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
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

            foreach ((Type _, string? id, string? group, bool _) in featureRegistry.All)
            {
                if (existingFeatures.TryGetValue(id, out Feature? existing))
                {
                    string desiredGroup = group ?? string.Empty;

                    if (!string.Equals(existing.Group, desiredGroup, StringComparison.Ordinal))
                    {
                        existing.Update(group: desiredGroup);
                    }

                    if (!string.Equals(existing.Description, existing.Description, StringComparison.Ordinal))
                    {
                        existing.Update(description: existing.Description);
                    }
                }
                else
                {
                    dbContext.Add(
                        Feature.Create(
                            group: group ?? string.Empty,
                            name: id,
                            isEnabled: true // initial default for brand-new features
                        )
                    );
                }
            }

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
}