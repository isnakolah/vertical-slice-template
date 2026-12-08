namespace VerticalSlice.Api.Features.FeatureManagement.Entities;

/// <summary>
/// A row that's part of the feature flag configuration: a <see cref="Feature"/> or a <see cref="FeatureOverride"/>.
/// Saving a change to one also changes <see cref="FeatureConfigurationVersion"/>, in the same transaction.
/// </summary>
public interface IFeatureConfiguration;

/// <summary>
/// The table's only row. <see cref="ApplicationDbContext"/> gives it a new <see cref="Token"/> in every save that adds,
/// changes or deletes an <see cref="IFeatureConfiguration"/> row, and commits both together. Each server reads the token
/// every few seconds and reloads the flags only when it differs from the one its snapshot was built at.
/// </summary>
/// <remarks>
/// A fresh random value rather than a counter: two servers saving at once would each add one to the same number and
/// write the same version, and a server that had read it in between would miss the second change. Two random tokens
/// never collide, so every committed change leaves a token no server has seen.
/// </remarks>
public sealed class FeatureConfigurationVersion : IBaseEntity
{
    public const int SingletonId = 1;

    private FeatureConfigurationVersion()
    {
    }

    public int Id { get; private init; }

    public Guid Token { get; private init; }

    /// <summary>The row, for a database that doesn't have it yet. Migrations seed it, so only a fresh in-memory database needs this.</summary>
    public static FeatureConfigurationVersion Create() => new() { Id = SingletonId, Token = Guid.NewGuid() };
}
