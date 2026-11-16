namespace VerticalSlice.Api.Common.Services;

public interface ICacheKeyBuilder<in TRequest>
{
    TimeSpan Ttl => TimeSpan.FromMinutes(5);

    ValueTask<string> BuildAsync(TRequest request, CancellationToken cancellationToken);
}