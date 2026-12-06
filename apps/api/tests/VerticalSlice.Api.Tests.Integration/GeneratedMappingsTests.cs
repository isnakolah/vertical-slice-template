using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Organizations.Entities;

using VerticalSlice.Api.Features.Organizations.ViewModels;
namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// Checks every mapping the endpoint writer generated, listed in <see cref="GeneratedMappings.All"/>: a DTO added
/// later is covered without a new test. The in-memory database runs any projection, so translation is checked
/// against SQL Server, offline.
/// </summary>
public class GeneratedMappingsTests
{
    public static TheoryData<string> Mappings() => [.. GeneratedMappings.All.Select(mapping => mapping.Destination.Name)];

    [Theory]
    [MemberData(nameof(Mappings))]
    public void Projection_translates_to_SQL(string dto)
    {
        GeneratedMapping mapping = GeneratedMappings.All.Single(m => m.Destination.Name == dto);
        using ApplicationDbContext context = SqlServerContext();

        // Owned types, such as Address, can't be queried on their own: their owner's projection covers them.
        if (context.Model.FindEntityType(mapping.Source) is not { } entityType || entityType.IsOwned())
            return;

        Func<string> translate = () => QueryOf(context, mapping).ToQueryString();

        translate.Should().NotThrow("EF has to translate the whole projection, nested DTOs included");
    }

    [Fact]
    public void Every_generated_DTO_is_listed()
    {
        HashSet<Type> mapped = GeneratedMappings.All.Select(mapping => mapping.Destination).ToHashSet();

        // Every view model is mapped by the writer: there's no other mapper left.
        IEnumerable<Type> expected = typeof(Program).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(type => type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IViewModel<>)));

        expected.Should().NotBeEmpty().And.BeSubsetOf(mapped);
    }

    [Fact]
    public void Organization_projection_reads_its_addresses_in_the_same_query()
    {
        using ApplicationDbContext context = SqlServerContext();

        string sql = context.Set<Organization>().ProjectToOrganizationViewModel().ToQueryString();

        sql.Should().Contain("[OrganizationAddresses]").And.Contain("[State]");
    }

    [Fact]
    public void Organization_maps_the_same_in_SQL_and_in_memory()
    {
        Organization organization = Organization.Create(name: "Acme", slug: "acme", description: "Makes things");
        organization.AddAddress(Address.Create(type: "Office", city: "Springfield", state: "Oregon", postalCode: "97477", country: "US", isPrimary: true, street: "1 Main Street"));

        // LINQ to objects runs the same expression EF translates.
        OrganizationViewModel projected = new[] { organization }.AsQueryable().ProjectToOrganizationViewModel().Single();
        OrganizationViewModel inMemory = organization.ToOrganizationViewModel();

        inMemory.Should().BeEquivalentTo(projected);
        inMemory.Status.Should().Be("Active");
        inMemory.Addresses.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Type = "Office",
            Primary = true,
            Street = "1 Main Street",
            City = "Springfield",
            State = "Oregon",
            PostalCode = "97477",
            Country = "US",
        });
    }

    // SQL Server contexts are only used offline here: nothing below opens a connection.
    private static ApplicationDbContext SqlServerContext() => TestDbContexts.SqlServer();

    private static IQueryable QueryOf(DbContext context, GeneratedMapping mapping)
    {
        IQueryable set = (IQueryable)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!
            .MakeGenericMethod(mapping.Source)
            .Invoke(context, null)!;

        MethodCallExpression select = Expression.Call(typeof(Queryable), nameof(Queryable.Select), [mapping.Source, mapping.Destination], set.Expression, Expression.Quote(mapping.Projection));

        return set.Provider.CreateQuery(select);
    }
}
