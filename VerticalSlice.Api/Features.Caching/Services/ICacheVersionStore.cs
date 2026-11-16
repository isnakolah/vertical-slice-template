using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api.Features.FeatureManagement.Services;

public interface ICacheVersionStore
{
    string GetCurrentVersion(ApplicationUserID userID, OrganizationID organizationID, string key = "");
    void IncrementUserVersion(ApplicationUserID userID);
    void IncrementSystemVersion();
    void IncrementOrganizationVersion(OrganizationID organizationID);
}

