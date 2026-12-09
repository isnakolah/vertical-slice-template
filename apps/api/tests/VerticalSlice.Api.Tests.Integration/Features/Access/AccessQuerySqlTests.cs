using System.Data;
using System.Text.RegularExpressions;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.UserManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Features.Access;

/// <summary>
/// The access rules as the app's database gets them, offline. The endpoint tests run on the in-memory provider, which would
/// also accept a query the database can't be sent. Whether the caller is a system admin is a query of its own, answered
/// here as each test says, and asked once per scope.
/// </summary>
public class AccessQuerySqlTests
{
    private static readonly Regex IsSystemAdmin = Sql.IsTrue("IsSystemAdmin");
    private static readonly Regex IsAdmin = Sql.IsTrue("IsAdmin");
    private static readonly string IsActive = $"{Sql.Name("Status")} = {Sql.Text("Active")}";
    private static readonly string FromMemberships = $"FROM {Sql.Name("OrganizationUser")}";

    private static (CurrentUserAccess Access, ScriptedDatabase Database) Caller(bool isSystemAdmin)
    {
        TestUser caller = TestUser.SignedIn(7);
        ScriptedDatabase database = new ScriptedDatabase(caller, sql => Answer(sql, isSystemAdmin));

        return (new CurrentUserAccess(database.Context, caller), database);
    }

    // The system-admin lookup gets the answer the test asked for; an admin check that asks it with the organization
    // gets a row saying why only if the caller is one. Any other question, about memberships, gets no.
    private static DataTable Answer(string sql, bool isSystemAdmin) =>
        !IsSystemAdmin.IsMatch(sql) ? ScriptedDatabase.Scalar(false)
        : !sql.Contains("UNION") ? ScriptedDatabase.Scalar(isSystemAdmin)
        : isSystemAdmin ? ScriptedDatabase.Scalar(1)
        : ScriptedDatabase.Empty<int>();

    [Fact(DisplayName = "Access SQL: visible users are a semi-join on the caller's memberships, with no system-admin test in it")]
    public async Task VisibleUsers_ForAMember_AreASemiJoin()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);
        ApplicationUserId userId = new ApplicationUserId(9);

        IQueryable<ApplicationUser> visible = await access.VisibleUsersAsync(CancellationToken.None);
        string sql = visible.Where(user => user.Id == userId).OrderBy(user => user.Id).Take(5).ToQueryString();

        sql.Should().Contain(IsActive)
            .And.Contain(FromMemberships)
            .And.Contain("UNION ALL")
            .And.NotMatchRegex(IsSystemAdmin);
    }

    [Fact(DisplayName = "Access SQL: a system admin's visible users, organizations and memberships have no access predicate")]
    public async Task SystemAdmin_GetsUnfilteredScopes()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: true);

        (await access.VisibleUsersAsync(CancellationToken.None)).ToQueryString().Should().NotContain(Sql.Name("OrganizationUser"));
        (await access.ManagedMembershipsAsync(CancellationToken.None)).ToQueryString().Should().NotMatchRegex(IsAdmin);

        string organizations = (await access.VisibleOrganizationsAsync(CancellationToken.None)).ToQueryString();
        organizations.Should().NotContain(Sql.Name("OrganizationUser")).And.Contain(Sql.IsFalse("o", "IsDeleted"));
    }

    [Fact(DisplayName = "Access SQL: visible organizations keep the soft-delete filter")]
    public async Task VisibleOrganizations_TranslateToSql()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);

        string sql = (await access.VisibleOrganizationsAsync(CancellationToken.None)).ToQueryString();

        sql.Should().Contain(IsActive).And.Contain(Sql.IsFalse("o", "IsDeleted")).And.NotMatchRegex(IsSystemAdmin);
    }

    [Fact(DisplayName = "Access SQL: managed memberships are those of organizations the caller is an admin of")]
    public async Task ManagedMemberships_TranslateToSql()
    {
        (CurrentUserAccess access, _) = Caller(isSystemAdmin: false);

        string sql = (await access.ManagedMembershipsAsync(CancellationToken.None)).ToQueryString();

        sql.Should().MatchRegex(IsAdmin).And.Contain(IsActive).And.NotMatchRegex(IsSystemAdmin);
    }

    [Theory(DisplayName = "Access SQL: whether the caller is a system admin is asked once per scope, however many checks use it")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SystemAdmin_IsAskedOncePerScope(bool isSystemAdmin)
    {
        (CurrentUserAccess access, ScriptedDatabase database) = Caller(isSystemAdmin);

        await access.VisibleUsersAsync(CancellationToken.None);
        await access.VisibleOrganizationsAsync(CancellationToken.None);
        await access.ManagedMembershipsAsync(CancellationToken.None);
        RequestErrors.Forbidden? forbidden = await access.RequireSystemAdminAsync(CancellationToken.None);

        forbidden.Should().Be(isSystemAdmin ? null : new RequestErrors.Forbidden());
        database.Commands.Should().ContainSingle().Which.Should().MatchRegex(IsSystemAdmin);
    }

    [Theory(DisplayName = "Access SQL: an admin check asks about the organization and the system admin in one query, and remembers the second")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequireAdminOf_IsOneQuery(bool isSystemAdmin)
    {
        (CurrentUserAccess access, ScriptedDatabase database) = Caller(isSystemAdmin);

        RequestErrors.Forbidden? ofOrganization = await access.RequireAdminOfAsync(new OrganizationId(3), CancellationToken.None);

        ofOrganization.Should().Be(isSystemAdmin ? null : new RequestErrors.Forbidden());
        database.Commands.Should().ContainSingle()
            .Which.Should().MatchRegex(IsSystemAdmin).And.MatchRegex(IsAdmin).And.Contain("UNION");

        // Known now: the next checks don't ask again.
        (await access.RequireSystemAdminAsync(CancellationToken.None)).Should().Be(ofOrganization);
        await access.VisibleUsersAsync(CancellationToken.None);
        database.Commands.Should().HaveCount(1);

        // Once the caller is known not to be a system admin, an admin check asks only about the organization.
        await access.RequireAdminOfAsync(new ApplicationUserId(9), CancellationToken.None);
        database.Commands.Should().HaveCount(isSystemAdmin ? 1 : 2);

        if (!isSystemAdmin)
            database.Commands[1].Should().MatchRegex(IsAdmin).And.NotMatchRegex(IsSystemAdmin);
    }
}
