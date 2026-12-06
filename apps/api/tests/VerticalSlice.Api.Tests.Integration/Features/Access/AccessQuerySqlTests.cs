using System.Data;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.Access;

/// <summary>
/// The access rules as SQL Server gets them, offline. The endpoint tests run on the in-memory provider, which would
/// also accept a query SQL Server can't be sent. Whether the caller is a system admin is a query of its own, answered
/// here as each test says, and asked once per scope.
/// </summary>
public class AccessQuerySqlTests
{
    private const string SystemAdminColumn = "[IsSystemAdmin] = CAST(1 AS bit)";

    private static (CurrentUserAccess Access, ScriptedSqlServer Database) Caller(bool isSystemAdmin)
    {
        TestUser caller = TestUser.SignedIn(7);
        ScriptedSqlServer database = new ScriptedSqlServer(caller, sql => Answer(sql, isSystemAdmin));

        return (new CurrentUserAccess(database.Context, caller), database);
    }

    // The system-admin lookup gets the answer the test asked for; an admin check that asks it with the organization
    // gets a row saying why only if the caller is one. Any other question, about memberships, gets no.
    private static DataTable Answer(string sql, bool isSystemAdmin) =>
        !sql.Contains(SystemAdminColumn) ? ScriptedSqlServer.Scalar(false)
        : !sql.Contains("UNION") ? ScriptedSqlServer.Scalar(isSystemAdmin)
        : isSystemAdmin ? ScriptedSqlServer.Scalar(1)
        : ScriptedSqlServer.Empty<int>();

    [Fact(DisplayName = "Access SQL: visible users are a semi-join on the caller's memberships, with no system-admin test in it")]
    public async Task VisibleUsers_ForAMember_AreASemiJoin()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);
        ApplicationUserId userId = new ApplicationUserId(9);

        IQueryable<ApplicationUser> visible = await access.VisibleUsersAsync(CancellationToken.None);
        string sql = visible.Where(user => user.Id == userId).OrderBy(user => user.Id).Take(5).ToQueryString();

        sql.Should().Contain("[Status] = N'Active'")
            .And.Contain("FROM [OrganizationUser]")
            .And.Contain("UNION ALL")
            .And.NotContain(SystemAdminColumn);
    }

    [Fact(DisplayName = "Access SQL: a system admin's visible users, organizations and memberships have no access predicate")]
    public async Task SystemAdmin_GetsUnfilteredScopes()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: true);

        (await access.VisibleUsersAsync(CancellationToken.None)).ToQueryString().Should().NotContain("[OrganizationUser]");
        (await access.ManagedMembershipsAsync(CancellationToken.None)).ToQueryString().Should().NotContain("[IsAdmin] = CAST(1 AS bit)");

        string organizations = (await access.VisibleOrganizationsAsync(CancellationToken.None)).ToQueryString();
        organizations.Should().NotContain("[OrganizationUser]").And.Contain("[o].[IsDeleted] = CAST(0 AS bit)");
    }

    [Fact(DisplayName = "Access SQL: visible organizations keep the soft-delete filter")]
    public async Task VisibleOrganizations_TranslateToSql()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);

        string sql = (await access.VisibleOrganizationsAsync(CancellationToken.None)).ToQueryString();

        sql.Should().Contain("[Status] = N'Active'").And.Contain("[o].[IsDeleted] = CAST(0 AS bit)").And.NotContain(SystemAdminColumn);
    }

    [Fact(DisplayName = "Access SQL: managed memberships are those of organizations the caller is an admin of")]
    public async Task ManagedMemberships_TranslateToSql()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);

        string sql = (await access.ManagedMembershipsAsync(CancellationToken.None)).ToQueryString();

        sql.Should().Contain("[IsAdmin] = CAST(1 AS bit)").And.Contain("[Status] = N'Active'").And.NotContain(SystemAdminColumn);
    }

    [Theory(DisplayName = "Access SQL: whether the caller is a system admin is asked once per scope, however many checks use it")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SystemAdmin_IsAskedOncePerScope(bool isSystemAdmin)
    {
        (CurrentUserAccess access, ScriptedSqlServer database) = Caller(isSystemAdmin);

        await access.VisibleUsersAsync(CancellationToken.None);
        await access.VisibleOrganizationsAsync(CancellationToken.None);
        await access.ManagedMembershipsAsync(CancellationToken.None);
        RequestErrors.Forbidden? forbidden = await access.RequireSystemAdminAsync(CancellationToken.None);

        forbidden.Should().Be(isSystemAdmin ? null : new RequestErrors.Forbidden());
        database.Commands.Should().ContainSingle().Which.Should().Contain(SystemAdminColumn);
    }

    [Theory(DisplayName = "Access SQL: an admin check asks about the organization and the system admin in one query, and remembers the second")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequireAdminOf_IsOneQuery(bool isSystemAdmin)
    {
        (CurrentUserAccess access, ScriptedSqlServer database) = Caller(isSystemAdmin);

        RequestErrors.Forbidden? ofOrganization = await access.RequireAdminOfAsync(new OrganizationId(3), CancellationToken.None);

        ofOrganization.Should().Be(isSystemAdmin ? null : new RequestErrors.Forbidden());
        database.Commands.Should().ContainSingle()
            .Which.Should().Contain(SystemAdminColumn).And.Contain("[IsAdmin] = CAST(1 AS bit)").And.Contain("UNION");

        // Known now: the next checks don't ask again.
        (await access.RequireSystemAdminAsync(CancellationToken.None)).Should().Be(ofOrganization);
        await access.VisibleUsersAsync(CancellationToken.None);
        database.Commands.Should().HaveCount(1);

        // Once the caller is known not to be a system admin, an admin check asks only about the organization.
        await access.RequireAdminOfAsync(new ApplicationUserId(9), CancellationToken.None);
        database.Commands.Should().HaveCount(isSystemAdmin ? 1 : 2);

        if (!isSystemAdmin)
            database.Commands[1].Should().Contain("[IsAdmin] = CAST(1 AS bit)").And.NotContain(SystemAdminColumn);
    }
}
