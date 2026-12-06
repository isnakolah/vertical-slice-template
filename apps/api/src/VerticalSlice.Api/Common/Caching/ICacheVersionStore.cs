using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;

namespace VerticalSlice.Api;

public interface ICacheVersionStore
{
    string GetCurrentVersion(ApplicationUserId userId, OrganizationId organizationId, string key = "");
    void IncrementUserVersion(ApplicationUserId userId);
    void IncrementSystemVersion();
    void IncrementOrganizationVersion(OrganizationId organizationId);
}

