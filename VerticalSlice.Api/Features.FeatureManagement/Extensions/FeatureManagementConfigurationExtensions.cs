using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

public static class FeatureManagementConfigurationExtensions
{
    public static IServiceCollection AddFeatureManagementConfiguration(this IServiceCollection services)
    {
        services.AddSingleton<IFeatureRegistry, FeatureRegistry>();
        
        services.AddScoped<IFeatureEvaluator, FeatureEvaluator>();

        return services;
    }

    public static async Task UseFeatureManagementConfiguration(this WebApplication builder)
    {
        using var scope = builder.Services.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var featureRegistry = scope.ServiceProvider.GetRequiredService<IFeatureRegistry>();

        // SQL Server enforces unique names, but the in-memory provider doesn't: hosts starting together
        // on a shared in-memory database, as the tests do, can both insert the same feature.
        var existingFeatures = (
            await dbContext
                .GetQueryable<Feature>()
                .IgnoreQueryFilters([QueryFilters.SoftDelete])
                .ToArrayAsync()
        ).DistinctBy(f => f.Name).ToDictionary(f => f.Name, f => f);

        foreach (var (_, id, group, _) in featureRegistry.All)
        {
            if (existingFeatures.TryGetValue(id, out var existing))
            {
                var desiredGroup = group ?? string.Empty;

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

        await dbContext.SaveChangesAsync();
    }
}