using VerticalSlice.Api.Features.FeatureManagement.Entities;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Features.FeatureManagement.Queries;

using FeatureGetListOutcome = Outcome<
    Page<FeatureSettingsViewModel>,
    PagingErrors.InvalidCursor,
    RequestErrors.Invalid>;

/// <summary>List features</summary>
/// <remarks>
/// Returns a page of every feature, deprecated ones included, with its global state, its kill switch and how many
/// organizations and users override it, as { <see cref="Page{T}.Data"/>, <see cref="Page{T}.NextCursor"/> }. Pass
/// <see cref="Page{T}.NextCursor"/> back as <paramref name="Cursor"/> for the next page; it's left out on the last page.
/// Filter by <paramref name="Deprecated"/> and by <paramref name="Q"/>, which matches the start of a feature's name,
/// ignoring case. <paramref name="Sort"/> is <see cref="FeatureSettingsViewModel.Name"/>,
/// <see cref="FeatureSettingsViewModel.Group"/> or <see cref="FeatureSettingsViewModel.UpdatedAt"/>, with a leading '-' for
/// descending (default <see cref="FeatureSettingsViewModel.Name"/>). <paramref name="Limit"/> is at least 1 (default
/// <see cref="Paging.DefaultLimit"/>); more than <see cref="Paging.MaxLimit"/> is lowered to <see cref="Paging.MaxLimit"/>.
/// Only a system admin can use it; anyone else gets a <see cref="RequestErrors.Forbidden">403</see>.
/// </remarks>
/// <param name="Deprecated">
/// <see langword="true"/> for deprecated features only, <see langword="false"/> for the others only. Leave it out for both.
/// </param>
[Authorize]
[Query(Routes.Features.Collection)]
public sealed record FeatureGetListQuery(
        [FromQuery] bool? Deprecated = null,
        [FromQuery] string? Q = null,
        [FromQuery] string? Cursor = null,
        [FromQuery] int? Limit = null,
        [FromQuery] string? Sort = null
    ) : ISystemAdminRequest, IControlPlaneRequest, IPagedRequest<FeatureGetListQuery, Feature>, IHasRequestPromises<FeatureGetListQuery>
{
    public static void Promises(RequestPromises<FeatureGetListQuery> it) => it
        .IsSentBy(Audience.SystemAdmins)
        .Lists<Feature>(seenBy: Audience.SignedIn);

    public static SortKeys<Feature> Sorts { get; } = SortKeys.From(FeatureSettingsViewModel.Projection)
        .AddDefault(feature => feature.Name)
        .Add(feature => feature.Group)
        .Add(feature => feature.UpdatedAt);

    public void Validate(Rules rules) => Paging.Validate(rules, this);
}

public sealed class FeatureGetListQueryHandler(
        IApplicationDbContext dbContext,
        ICursorCodec cursors
    ) : IRequestHandler<FeatureGetListQuery, FeatureGetListOutcome>
{
    public async Task<FeatureGetListOutcome> HandleAsync(FeatureGetListQuery request, CancellationToken cancellationToken)
    {
        IQueryable<Feature> query = dbContext
            .GetQueryable<Feature>()
            .ConditionalWhere(
                condition: request.Deprecated.HasValue,
                predicate: feature => feature.IsDeprecated == request.Deprecated
            )
            // The start of the name, ignoring case: ToLower on both sides, as the providers compare text differently.
            .ConditionalWhere(
                condition: !string.IsNullOrWhiteSpace(request.Q),
                predicate: feature => feature.Name.ToLower().StartsWith(request.Q!.Trim().ToLower()));

        (PageQuery<Feature> page, PagingErrors.InvalidCursor? error) = await query
            .PageAsync(
                request: request,
                cursors: cursors,
                idSelector: feature => feature.Id,
                cancellationToken: cancellationToken);

        if (error is PagingErrors.InvalidCursor)
            return error;

        FeatureSettingsViewModel[] features = await page.Rows
            .ProjectToFeatureSettingsViewModel()
            .ToArrayAsync(cancellationToken);

        return page.ToPage(features, feature => feature.Id);
    }
}
