using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.Access;

/// <summary>
/// The access rules as SQL Server gets them, offline. The endpoint tests run on the in-memory provider, which would
/// also accept a query SQL Server can't be sent.
/// </summary>
public class AccessQuerySqlTests
{
    private readonly ApplicationDbContext _dbContext = TestDbContexts.SqlServer(TestUser.SignedIn(7));

    private CurrentUserAccess Access => new(_dbContext, TestUser.SignedIn(7));

    [Fact(DisplayName = "Access SQL: visible users are filtered in the database, as is one of them by ID")]
    public void VisibleUsers_TranslateToSql()
    {
        ApplicationUserId userId = new ApplicationUserId(9);

        string sql = Access.VisibleUsers().Where(user => user.Id == userId).OrderBy(user => user.Id).Take(5).ToQueryString();

        sql.Should().Contain("[IsSystemAdmin] = CAST(1 AS bit)")
            .And.Contain("[Status] = N'Active'")
            .And.Contain("FROM [OrganizationUser]");
    }

    [Fact(DisplayName = "Access SQL: visible organizations keep the soft-delete filter")]
    public void VisibleOrganizations_TranslateToSql()
    {
        string sql = Access.VisibleOrganizations().ToQueryString();

        sql.Should().Contain("[IsSystemAdmin] = CAST(1 AS bit)").And.Contain("[o].[IsDeleted] = CAST(0 AS bit)");
    }

    [Fact(DisplayName = "Access SQL: managed memberships are those of organizations the caller is an admin of")]
    public void ManagedMemberships_TranslateToSql()
    {
        string sql = Access.ManagedMemberships().ToQueryString();

        sql.Should().Contain("[IsAdmin] = CAST(1 AS bit)").And.Contain("[Status] = N'Active'");
    }
}
