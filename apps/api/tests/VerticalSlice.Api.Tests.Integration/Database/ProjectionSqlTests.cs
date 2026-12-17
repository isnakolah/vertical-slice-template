using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api.Tests.Integration.Database;

/// <summary>
/// Every view model's SQL projection, as the app's database gets it, offline. A strong ID is sent to clients encoded
/// (<c>"VBxbPOBAZ9m"</c>), and only C# can encode it: an ID cast to text in SQL reaches the client as the raw row number
/// (<c>"8"</c>). The in-memory provider runs projections in C#, so the endpoint tests can't see this.
/// </summary>
public sealed class ProjectionSqlTests
{
    // CAST("u"."Id" AS TEXT), CAST([u].[RoleId] AS nvarchar(max)), "u"."Id"::text: an ID column turned into text.
    private static readonly Regex IdAsText = new(
        @"CAST\(\s*[\[""`]?\w+[\]""`]?\.[\[""`]?\w*Id[\]""`]?\s+AS\b|[\]""`]\w*Id[\]""`]?::(text|character varying)",
        RegexOptions.IgnoreCase);

    // An owned type, such as Address, has no query of its own: its owner's projection inlines it.
    public static TheoryData<string> Projections
    {
        get
        {
            using ApplicationDbContext context = TestDbContexts.Relational();

            return [.. ProjectionFields()
                .Where(projection => context.Model.FindEntityType(EntityOf(projection))?.IsOwned() is false)
                .Select(projection => projection.DeclaringType!.Name)];
        }
    }

    [Theory(DisplayName = "Projection SQL: a view model's IDs are read as numbers and encoded in C#, never cast to text in SQL")]
    [MemberData(nameof(Projections))]
    public void Ids_are_encoded_in_CSharp(string viewModel)
    {
        FieldInfo projection = ProjectionFields().Single(candidate => candidate.DeclaringType!.Name == viewModel);
        LambdaExpression lambda = (LambdaExpression)projection.GetValue(null)!;

        using ApplicationDbContext context = TestDbContexts.Relational();
        string sql = Query(context, EntityOf(projection), lambda).ToQueryString();

        IdAsText.Matches(sql).Select(match => match.Value).Should().BeEmpty(
            $"{viewModel}.Projection must leave each ID as its number for C# to encode. Its SQL:{Environment.NewLine}{sql}");
    }

    private static IEnumerable<FieldInfo> ProjectionFields() =>
        typeof(ApplicationDbContext).Assembly.GetTypes()
            .Select(type => type.GetField("Projection", BindingFlags.Public | BindingFlags.Static))
            .OfType<FieldInfo>()
            .Where(projection => typeof(LambdaExpression).IsAssignableFrom(projection.FieldType))
            .OrderBy(projection => projection.DeclaringType!.Name, StringComparer.Ordinal);

    private static Type EntityOf(FieldInfo projection) =>
        ((LambdaExpression)projection.GetValue(null)!).Parameters[0].Type;

    private static IQueryable Query(ApplicationDbContext context, Type entity, LambdaExpression projection)
    {
        object set = typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(entity).Invoke(context, null)!;

        MethodInfo select = typeof(Queryable).GetMethods()
            .First(method => method.Name == nameof(Queryable.Select) && method.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2)
            .MakeGenericMethod(entity, projection.ReturnType);

        return (IQueryable)select.Invoke(null, [set, projection])!;
    }
}
