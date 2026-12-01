// Written by VerticalSlice.Api.EndpointWriter before each build. Don't edit this file: it lists
// every view model with a generated mapping, so tests can check each one translates to SQL and matches in memory.
#nullable enable

namespace VerticalSlice.Api;

public static class GeneratedMappings
{
    public static global::System.Collections.Generic.IReadOnlyList<global::VerticalSlice.Api.GeneratedMapping> All { get; } =
    [
        new(typeof(global::VerticalSlice.Api.Features.FeatureManagement.Entities.FeatureOverride), typeof(global::VerticalSlice.Api.Features.FeatureManagement.ViewModels.FeatureViewModel), global::VerticalSlice.Api.Features.FeatureManagement.ViewModels.FeatureViewModel.Projection, source => global::VerticalSlice.Api.Features.FeatureManagement.ViewModels.FeatureViewModel.From((global::VerticalSlice.Api.Features.FeatureManagement.Entities.FeatureOverride)source)),
        new(typeof(global::VerticalSlice.Api.Features.Organizations.Entities.Address), typeof(global::VerticalSlice.Api.Features.Organizations.ViewModels.AddressViewModel), global::VerticalSlice.Api.Features.Organizations.ViewModels.AddressViewModel.Projection, source => global::VerticalSlice.Api.Features.Organizations.ViewModels.AddressViewModel.From((global::VerticalSlice.Api.Features.Organizations.Entities.Address)source)),
        new(typeof(global::VerticalSlice.Api.Features.Organizations.Entities.Organization), typeof(global::VerticalSlice.Api.Features.Organizations.ViewModels.OrganizationViewModel), global::VerticalSlice.Api.Features.Organizations.ViewModels.OrganizationViewModel.Projection, source => global::VerticalSlice.Api.Features.Organizations.ViewModels.OrganizationViewModel.From((global::VerticalSlice.Api.Features.Organizations.Entities.Organization)source)),
    ];
}
