using System.Text.RegularExpressions;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Todos.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// The named query filters, read from the SQL Server SQL they produce: offline, so they run anywhere. The
/// in-memory provider runs filters as C#, so it can't show what SQL Server is sent. That's how a tenant value
/// baked into a cached query would hide in the endpoint tests. The endpoint tests cover the behavior end to end.
/// </summary>
public partial class TenantQueryFilterTests
{
    [Fact(DisplayName = "Tenant filter: each context's user is sent as a parameter of one shared query")]
    public void Tenant_UserIsAParameterOfOneSharedQuery()
    {
        string user1 = TestDbContexts.SqlServer(TestUser.SignedIn(1)).GetQueryable<Todo>().ToQueryString();
        string user2 = TestDbContexts.SqlServer(TestUser.SignedIn(2)).GetQueryable<Todo>().ToQueryString();

        TenantUserIdOf(user1).Should().Be("1");
        TenantUserIdOf(user2).Should().Be("2");
        WithoutParameters(user1).Should().Be(WithoutParameters(user2), "the user's ID is a parameter, not part of the query");
    }

    [Fact(DisplayName = "Tenant filter: a todo is visible only through an active, undeleted membership of its organization")]
    public void Tenant_ScopesOrganizationOwnedRows()
    {
        string sql = TestDbContexts.SqlServer().GetQueryable<Todo>().ToQueryString();

        sql.Should().Contain("FROM [OrganizationUser]")
            .And.Contain("[OrganizationId] = [t].[OrganizationId]")
            .And.Contain("[UserId] = @ef_filter__TenantUserId")
            .And.Contain("[Status] = N'Active'");
    }

    [Fact(DisplayName = "Tenant filter: organizations are limited to those the user is an active member of")]
    public void Tenant_ScopesOrganizations()
    {
        string sql = TestDbContexts.SqlServer().GetQueryable<Organization>().ToQueryString();

        sql.Should().Contain("FROM [OrganizationUser]").And.Contain("[UserId] = @ef_filter__TenantUserId");
    }

    [Fact(DisplayName = "Tenant filter: with nobody signed in, a scoped query throws and says how to opt out")]
    public void Tenant_NoUser_Throws()
    {
        Func<string> query = () => TestDbContexts.SqlServer(TestUser.Nobody).GetQueryable<Todo>().ToQueryString();

        query.Should().Throw<InvalidOperationException>()
            .WithMessage("*no user is signed in*IgnoreQueryFilters([QueryFilters.Tenant])*");
    }

    [Fact(DisplayName = "Tenant filter: turning it off by name needs no user and keeps soft delete")]
    public void Tenant_IgnoredByName_KeepsSoftDelete()
    {
        string sql = TestDbContexts.SqlServer(TestUser.Nobody).GetQueryable<Todo>().IgnoreQueryFilters([QueryFilters.Tenant]).ToQueryString();

        sql.Should().NotContain("[OrganizationUser]").And.Contain("[t].[IsDeleted] = CAST(0 AS bit)");
    }

    [Fact(DisplayName = "Soft delete filter: turning it off by name keeps tenant scoping, and deleted memberships still don't count")]
    public void SoftDelete_IgnoredByName_KeepsTenant()
    {
        string sql = TestDbContexts.SqlServer().GetQueryable<Todo>().IgnoreQueryFilters([QueryFilters.SoftDelete]).ToQueryString();

        // Turning soft delete off drops it from the membership subquery too, which is why the tenant filter checks
        // a membership's IsDeleted itself.
        sql.Should().NotContain("[t].[IsDeleted] = CAST(0 AS bit)")
            .And.Contain("[UserId] = @ef_filter__TenantUserId")
            .And.Contain("[o].[IsDeleted] = CAST(0 AS bit)");
    }

    [Fact(DisplayName = "Tenant filter: every organization-owned entity has it")]
    public void Tenant_CoversEveryOrganizationOwnedEntity()
    {
        using ApplicationDbContext context = TestDbContexts.SqlServer();

        IEntityType[] owned = context.Model.GetEntityTypes()
            .Where(type => type.BaseType is null && typeof(IOrganizationOwned).IsAssignableFrom(type.ClrType))
            .ToArray();

        owned.Should().NotBeEmpty();

        foreach (IEntityType? type in owned.Append(context.Model.FindEntityType(typeof(Organization))!))
            type.FindDeclaredQueryFilter(QueryFilters.Tenant).Should().NotBeNull(because: $"{type.ClrType.Name} must be scoped to its organization");
    }

    [Fact(DisplayName = "Soft delete filter: every entity with IsDeleted has it, under its name")]
    public void SoftDelete_CoversEveryDeletableEntity()
    {
        using ApplicationDbContext context = TestDbContexts.SqlServer();

        IEntityType[] deletable = context.Model.GetEntityTypes()
            .Where(type => type.BaseType is null && !type.IsOwned() && type.ClrType.GetProperty("IsDeleted")?.PropertyType == typeof(bool))
            .ToArray();

        deletable.Should().NotBeEmpty();

        foreach (IEntityType? type in deletable)
            type.FindDeclaredQueryFilter(QueryFilters.SoftDelete).Should().NotBeNull(because: $"{type.ClrType.Name} must hide deleted rows");
    }

    private static string TenantUserIdOf(string sql) => TenantUserIdDeclaration().Match(sql).Groups["value"].Value;

    private static string WithoutParameters(string sql) => DeclareLines().Replace(sql, "").Trim();

    [GeneratedRegex(@"DECLARE @ef_filter__TenantUserId int = (?<value>\d+);")]
    private static partial Regex TenantUserIdDeclaration();

    [GeneratedRegex(@"^DECLARE .*$", RegexOptions.Multiline)]
    private static partial Regex DeclareLines();
}
