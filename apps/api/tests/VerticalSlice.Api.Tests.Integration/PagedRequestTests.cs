using System.Linq.Expressions;
using System.Reflection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;
using VerticalSlice.Api.Features.Organizations.Entities;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.Entities;
using VerticalSlice.Api.Features.Todos.Queries;
using VerticalSlice.Api.Features.Todos.ViewModels;

namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// What every <see cref="IPagedRequest{TSelf, TRow}"/> must do, and what it gets: it checks its limit and sort, its
/// cursor is tied to its filters, and its sorts are in the OpenAPI document.
/// </summary>
public class PagedRequestTests(
    CustomWebApplicationFactory factory
) : IntegrationTestBase(factory)
{
    private readonly CustomWebApplicationFactory _factory = factory;

    private static readonly Type[] ListRequests = typeof(TodoGetListQuery).Assembly.GetTypes()
        .Where(type => type.GetInterfaces().Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IPagedRequest<,>)))
        .ToArray();

    [Fact(DisplayName = "Paging: the cursor's filter hash covers every filter, and none of cursor, limit and sort")]
    public void HashRequestFilters_CoversTheFiltersOnly()
    {
        string all = Paging.HashRequestFilters(new TodoGetListQuery(Completed: true, Q: "milk"));

        Paging.HashRequestFilters(new TodoGetListQuery(Completed: true, Q: "milk", Cursor: "abc", Limit: 5, Sort: "title"))
            .Should().Be(all, because: "paging isn't a filter: the next page sends another cursor, and may change the limit");
        Paging.HashRequestFilters(new TodoGetListQuery(Completed: false, Q: "milk")).Should().NotBe(all);
        Paging.HashRequestFilters(new TodoGetListQuery(Completed: true, Q: "bread")).Should().NotBe(all);
        Paging.HashRequestFilters(new TodoGetListQuery(Completed: null, Q: "milk")).Should().NotBe(all, because: "no filter isn't the same as false");
    }

    [Fact(DisplayName = "Paging: every list's default sort is one of the sorts it offers")]
    public void DefaultSorts_AreOffered()
    {
        ListRequests.Should().NotBeEmpty();

        foreach (Type request in ListRequests)
        {
            ISortKeys sorts = SortKeysOf(request);
            string field = sorts.DefaultSort.TrimStart('-');

            sorts.Fields.Should().Contain(field, because: $"{request.Name}'s default sort is {sorts.DefaultSort}");
        }
    }

    [Fact(DisplayName = "Paging: every list's Validate checks its limit and sort")]
    public void EveryList_ChecksItsLimitAndSort()
    {
        ListRequests.Should().NotBeEmpty();

        foreach (Type request in ListRequests)
        {
            // The compiler asks for a Validate, but can't tell whether it calls Paging.Validate.
            CheckWith(request, limit: 0, sort: "-notASort").ByField.Keys.Should()
                .Contain(["limit", "sort"], because: $"{request.Name}.Validate must call Paging.Validate(rules, this)");
        }
    }

    [Fact(DisplayName = "Paging: a limit over 100 is lowered, not refused")]
    public void LargeLimit_IsValid()
    {
        Validation.Check(new TodoGetListQuery(Sort: "-title", Limit: 500)).IsValid.Should().BeTrue(because: "a limit over 100 is lowered, not refused");
    }

    [Fact(DisplayName = "Paging: the OpenAPI document lists each list's sorts, both directions, and its default")]
    public void OpenApi_ListsTheSorts()
    {
        OpenApiDocument document = _factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");

        IOpenApiSchema sort = document.Paths["/api/v1/todos"].Operations![HttpMethod.Get].Parameters!
            .Single(parameter => parameter.Name == "sort").Schema!;

        sort.Enum!.Select(value => value!.GetValue<string>()).Should().Equal("createdAt", "-createdAt", "title", "-title");
        sort.Default!.GetValue<string>().Should().Be("-createdAt");
    }

    private static ISortKeys SortKeysOf(Type request) =>
        (ISortKeys)request.GetProperty("Sorts", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

    // The request with this limit and sort, and every other member left at its default.
    private static ValidationErrors CheckWith(Type request, int limit, string sort)
    {
        ConstructorInfo constructor = request.GetConstructors().Single();

        object?[] arguments = constructor.GetParameters()
            .Select(parameter => parameter.Name switch
            {
                nameof(IPagedRequest.Limit) => limit,
                nameof(IPagedRequest.Sort) => sort,
                _ when parameter.HasDefaultValue => parameter.DefaultValue,
                _ => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null,
            })
            .ToArray();

        return (ValidationErrors)typeof(Validation).GetMethod(nameof(Validation.Check))!
            .MakeGenericMethod(request)
            .Invoke(null, [constructor.Invoke(arguments), null])!;
    }

    [Fact(DisplayName = "Sorts: a member's name is the response's, and its column is the one the mapping reads")]
    public void Sorts_ComeFromTheViewModel()
    {
        SortKeys<OrganizationUser> sorts = SortKeys.From(OrganizationMemberViewModel.Projection)
            .AddDefault(member => member.CreatedAt)
            .Add(member => member.LastName)
            .Add("userEmail", member => member.User.Email);

        sorts.DefaultSort.Should().Be("createdAt");
        sorts.Fields.Should().Equal("createdAt", "lastName", "userEmail");
        ColumnOf(sorts, "createdAt").Should().Be("from => from.CreatedOn");
        ColumnOf(sorts, "lastName").Should().Be("from => from.User.LastName", because: "the mapping may read another entity");
        ColumnOf(sorts, "userEmail").Should().Be("member => member.User.Email");
    }

    [Fact(DisplayName = "Sorts: a member that can be null, isn't in the response, or isn't a member is refused")]
    public void Sorts_RefuseWhatCannotWork()
    {
        SortKeys<Todo, TodoViewModel> sorts = SortKeys.From(TodoViewModel.Projection);

        ((Action)(() => sorts.Add(todo => todo.CompletedAt))).Should().Throw<ArgumentException>().WithMessage("*can be null*");
        ((Action)(() => sorts.Add(todo => todo.Notes))).Should().Throw<ArgumentException>().WithMessage("*can be null*");
        ((Action)(() => sorts.Add("completedOn", todo => todo.CompletedOn))).Should().Throw<ArgumentException>().WithMessage("*can be null*");
        ((Action)(() => sorts.Add(todo => todo.Version))).Should().Throw<ArgumentException>().WithMessage("*isn't in the response*");
        ((Action)(() => sorts.Add(todo => todo.Title.Length))).Should().Throw<ArgumentException>().WithMessage("*must name a member*");
        sorts.Fields.Should().BeEmpty();
    }

    [Fact(DisplayName = "Sorts: a list has exactly one default")]
    public void Sorts_HaveOneDefault()
    {
        SortKeys<Todo, TodoViewModel> sorts = SortKeys.From(TodoViewModel.Projection).Add(todo => todo.Title);

        ((Func<string>)(() => sorts.DefaultSort)).Should().Throw<InvalidOperationException>().WithMessage("*no default*");

        sorts.AddDefaultDescending(todo => todo.CreatedAt).DefaultSort.Should().Be("-createdAt");

        ((Action)(() => sorts.AddDefault(todo => todo.UpdatedAt))).Should().Throw<InvalidOperationException>().WithMessage("*two defaults*");
    }

    private static string ColumnOf<TRow>(SortKeys<TRow> sorts, string field) => sorts.ColumnFor(field).ApplyColumnTo(new ColumnText<TRow>());

    private sealed class ColumnText<TRow> : ISortColumnHandler<TRow, string>
    {
        public string HandleColumn<TKey>(Expression<Func<TRow, TKey>> column) => column.ToString();
    }
}
