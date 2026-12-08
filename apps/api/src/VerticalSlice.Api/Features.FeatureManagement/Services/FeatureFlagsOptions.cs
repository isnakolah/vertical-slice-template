namespace VerticalSlice.Api.Features.FeatureManagement.Services;

/// <summary>
/// How each server keeps its flag snapshot current. A change made on another server applies here within
/// <see cref="PollInterval"/> + <see cref="PollJitter"/> + the time a reload takes; one made on this server applies at once.
/// </summary>
[Options("FeatureFlags")]
public sealed class FeatureFlagsOptions
{
    /// <summary>How often the version row is read. Ten servers at 5 seconds read it twice a second in total.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Up to this much is added to each wait at random, so servers started together don't read in step.</summary>
    public TimeSpan PollJitter { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long startup waits for the first load before serving with declared defaults.</summary>
    public TimeSpan StartupTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
