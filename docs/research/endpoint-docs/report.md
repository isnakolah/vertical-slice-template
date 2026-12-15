# Where should an endpoint's summary and description be written?

**Status:** option A was chosen and built on 2026-12-15, with the members list as the first endpoint. The other 44 were converted the same day. "Today" below means before that change. See [What was built](#what-was-built).

## Recommendation

Write them as doc comments on the request, and keep only the route in the attribute (option A):

```csharp
/// <summary>List an organization's members</summary>
/// <remarks>
/// Returns the organization's memberships, your own included. Needs an active member of
/// the organization, or a system admin. Another organization is a 404, the same as one
/// that doesn't exist.
/// </remarks>
[Authorize]
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(
```

The text reads as prose, stays beside the request and shows on hover. The endpoint writer can already read it. If doc comments feel wrong for public API text, a docs class (option D) is the next best choice.

## The problem

Today both texts are arguments of the route attribute, as they were on [`OrganizationMemberGetListQuery`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Queries/OrganizationMemberGetListQuery.cs#L32):

```csharp
[Authorize]
[Query(
    route: Routes.Organizations.Members,
    summary: "List an organization's members",
    description: "Returns a page of the organization's memberships, your own included, as { data, nextCursor }. Pass nextCursor back as..."
)]
public sealed record OrganizationMemberGetListQuery(
```

- **Long text on one line.** The median description in `api.json` is 217 characters and the longest is 611. Of 47 operations, 27 are over 200.
- **Two jobs in one attribute.** The route, method and success status decide how the endpoint behaves. The text only describes it, but takes up most of the space.
- **Empty text compiles.** The arguments are required, but `summary: ""` passes.

## How it works now

1. [`ReadRoute`](../../../packages/dotnet/VerticalSlice.Generator/TypeFacts.cs#L342) reads the attribute from source, before the app compiles.
2. [`EmitEndpoint`](../../../packages/dotnet/VerticalSlice.EndpointWriter/EndpointsEmitter.cs#L145) writes `.WithSummary("...")` and `.WithDescription("...")` into the feature's `*Endpoints.cs`.
3. [`HttpContractOperationFilter`](../../../packages/dotnet/VerticalSlice.Kernel/OpenApi/HttpContractOperationFilter.cs#L29) adds the parameters, headers and examples.

So the choice depends on what the writer can read at build time:

| Needed at build time | Why |
|---|---|
| Method and route | To order the endpoints, choose filters by method and write literal routes, which Rider's Endpoints window needs |
| Summary and description | Only to copy them. The generated code could refer to a member instead |

That's why every option except F keeps the route in the attribute. `[Query]` or `[CreateCommand]` also says which method and success status the endpoint has, in one short line.

## The options at a glance

| | Text is | Text left out or empty | Writer change | Per endpoint |
|---|---|---|---|---|
| Today | In the attribute | Left out: compile error. Empty: passes | None | None |
| **A. Doc comments** | **Above the request** | **Build error (to add)** | **Small to medium** | **Move the text** |
| B. Raw strings or a second attribute | In an attribute | As today | None or small | Reformat |
| C. Members on the request | Inside the request | Build error (to add) | Small | Move the text |
| D. A docs class | In its own class | Build error (to add) | Medium | One class |
| E. A customize method | Inside the request | Needs a test | Small | One method |
| F. A fluent definition | Inside the request, with the route | Needs a test | Large | One method |
| G. A Markdown file | In its own file | Build error (to add) | Medium | One file |
| H. Constants per feature | In one file per feature | Empty: passes | None | Move the text |
| I. Derived from the name | Nowhere | Can't be missing | Small | None |

The examples below shorten the description so the shapes are easy to compare.

## Options

### A. Doc comments

A command works the same way, and `location` stays because it affects the response:

```csharp
/// <summary>Add a member to an organization</summary>
/// <remarks>
/// Creates a user as a member of the organization and returns the membership. Both start
/// inactive: activate them with POST /users/{id}/activate.
/// </remarks>
[Authorize]
[PasswordRateLimited]
[CreateCommand(Routes.Organizations.Members, location: Routes.Organizations.MemberUser)]
public sealed record OrganizationUserCreateCommand(
```

It could also replace `[Description]` on parameters, as a later step:

```csharp
/// <param name="Status">Pending, Active, Inactive or Suspended. Leave it out for all of them.</param>
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(
        [FromRoute] OrganizationId OrganizationId,
        [FromQuery] string? Status = null,
```

**For**
- It's the C# convention for describing a type, and editors wrap, fold and show it.
- ASP.NET Core's own OpenAPI package [reads doc comments](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/openapi-comments) too, so the idea is familiar.
- None of the request types has a doc comment today, so nothing clashes.

**Against**
- A comment becomes part of the public contract. Notes for developers must use `//`.
- `<` and `&` must be escaped. No current text contains either.
- The compiler doesn't check it, so the writer has to.

I ran a scratch program, outside the repo, with the Roslyn version and default settings the writer uses:

| Comment | What Roslyn returns |
|---|---|
| `<summary>`, `<remarks>` and `<param>` above the attributes | All of the text |
| `{ data, nextCursor }` and apostrophes | Unchanged |
| `<see cref="Limit"/>` | `P:Good.Limit`, a C# name clients don't know |
| An unescaped `<` | **No text**, only a "badly formed" note |
| A comment below the attribute | **Nothing** |

The last two would silently publish an endpoint without docs, so the writer must fail the build for them.

### B. Raw strings or a second attribute

Today's attribute already accepts a raw string, with no change to the writer:

```csharp
[Query(
    route: Routes.Organizations.Members,
    summary: "List an organization's members",
    description: """
        Returns the organization's memberships, your own included.
        Needs an active member of the organization, or a system admin.
        """
)]
```

Line breaks would end up in `api.json` unless the writer joins the lines. Or the text gets an attribute of its own:

```csharp
[Query(Routes.Organizations.Members)]
[EndpointDocs("List an organization's members", """
    Returns the organization's memberships, your own included.
    Needs an active member of the organization, or a system admin.
    """)]
```

This is the cheapest fix for long lines, and the second form separates the two jobs. But the text is still in an attribute. ASP.NET Core has `[EndpointSummary]` and `[EndpointDescription]` for the same purpose.

### C. Members on the request

```csharp
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(...)
    : IPagedRequest<OrganizationMemberGetListQuery, OrganizationUser>
{
    public const string Summary = "List an organization's members";
    public const string Description = """
        Returns the organization's memberships, your own included.
        Needs an active member of the organization, or a system admin.
        """;
```

This is plain C#, with no escaping. The scratch program read the constant's value, so the writer can check for empty text. But every request gets two members that have nothing to do with its data, between its parameters and `Validate`.

### D. A docs class

```csharp
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(...)

public sealed class OrganizationMemberGetListDocs : EndpointDocs<OrganizationMemberGetListQuery>
{
    public override string Summary => "List an organization's members";
    public override string Description => """
        Returns the organization's memberships, your own included.
        Needs an active member of the organization, or a system admin.
        """;
}
```

FastEndpoints has this as [`Summary<TEndpoint>`](https://fast-endpoints.com/docs/swagger-support). The request stays clean, the compiler requires both members, and there's room for examples later. The cost is 45 more classes. If they sit in other files, it's easier to change an endpoint and forget its docs.

### E. A customize method

```csharp
[Query(Routes.Organizations.Members)]
public sealed record OrganizationMemberGetListQuery(...)
{
    public static void Customize(IEndpointConventionBuilder endpoint) => endpoint
        .WithSummary("List an organization's members")
        .WithDescription("Returns the organization's memberships, your own included.");
}
```

Immediate.Apis, also a source generator, has [`CustomizeEndpoint`](https://immediateplatform.dev/docs/Immediate.Apis/customizing-endpoints). The writer would only have to call the method. But the method can change anything, including responses and authorization that the writer works out today. That makes it more useful as a way out for unusual endpoints than as the place for docs.

### F. A fluent definition

```csharp
public sealed record OrganizationMemberGetListQuery(...)
{
    public static void Configure(EndpointDefinition endpoint) => endpoint
        .Get(Routes.Organizations.Members)
        .Summary("List an organization's members")
        .Description("Returns the organization's memberships, your own included.");
}
```

This is the only option without any route attribute. But the writer reads source and doesn't run it, so it would have to interpret this method and reject anything it can't follow, such as an `if`. The alternative is to give up part of the generated code.

### G. A Markdown file

```text
Queries/
  OrganizationMemberGetListQuery.cs
  OrganizationMemberGetListQuery.md
```

```markdown
# List an organization's members

Returns the organization's memberships, your own included.

Needs an active member of the organization, or a system admin.
```

This is the best place for long text with tables or examples, and people who don't write C# can edit it. But our descriptions are a few sentences, and the text would no longer be visible beside the code. The build would also have to track the new files.

### H. Constants per feature

```csharp
[Query(
    route: Routes.Organizations.Members,
    summary: EndpointText.Organizations.ListMembers.Summary,
    description: EndpointText.Organizations.ListMembers.Description)]
```

It works today, like `Routes`. Seeing a feature's text in one file helps keep the wording consistent. But the attribute is still long, and you have to open another file to read what it says. Routes are constants because code shares them; this text is used once.

### I. Derived from the name

`TodoGetListQuery` could become "List todos" without anyone writing it. That only covers the summary, and names such as `OrganizationUserCreateCommand` would give "Create an organization user" instead of "Add a member to an organization". The description still needs a home.

## What was built

The comment on [`OrganizationMemberGetListQuery`](../../../apps/api/src/VerticalSlice.Api/Features.Organizations/Queries/OrganizationMemberGetListQuery.cs#L32) links every name it mentions. This is part of it:

```csharp
/// Filter by <paramref name="Status"/>: <see cref="OrganizationUserStatus"/>; leave it out for all of them.
/// <paramref name="Sort"/> is <see cref="OrganizationMemberViewModel.CreatedAt"/> or
/// <see cref="OrganizationMemberViewModel.LastName"/>, with a leading '-' for descending
```

The build publishes it as:

> Filter by status: Pending, Active, Inactive or Suspended; leave it out for all of them. sort is createdAt or lastName, with a leading '-' for descending

One comment does both jobs. In the editor the links can be followed, and a rename updates them. In the document each one is the name clients know, so adding a status to the enum updates the text too. The README's [Add a feature](../../../README.md#add-a-feature) lists what each kind of link becomes.

1. **[`EndpointDocsReader`](../../../packages/dotnet/VerticalSlice.EndpointWriter/EndpointDocsReader.cs#L23) reads the comment in the writer.** The source generator can't: the compiler drops doc comments when a project doesn't produce a documentation file, and ours don't.
2. **Text that can't be published fails the build** with `ELG025`: none at all, a comment below the attributes, an unescaped `<`, a link that goes nowhere, or a link to something clients have no name for.
3. **`<param>` replaces `[Description]`**, through [`DescribesParameter`](../../../packages/dotnet/VerticalSlice.Kernel/OpenApi/ParameterDescriptions.cs#L17). `cursor`, `limit`, `sort` and IDs keep their shared descriptions.
4. **Both styles work while endpoints are converted.** Text in both places on one request is an error.

`api.json` came out identical after the members list was converted, so no text was lost. [`EndpointDocsReaderTests`](../../../apps/api/tests/VerticalSlice.Api.Tests.Integration/Generator/EndpointDocsReaderTests.cs#L11) covers what each tag becomes and each error.

## What's left

1. **Convert the other 44 endpoints** (done). `api.json` changed in four descriptions only, where a typed path became the endpoint's real method and route.
2. **Remove `summary` and `description`** from [`QueryAttribute`](../../../packages/dotnet/VerticalSlice.Kernel/Pipeline/QueryAttribute.cs#L11) and [`CommandAttribute`](../../../packages/dotnet/VerticalSlice.Kernel/Pipeline/CommandAttribute.cs#L23), so there's one way to do it.

## Sources

- [ASP.NET Core: OpenAPI and XML documentation comments](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/openapi-comments)
- [ASP.NET Core: OpenAPI metadata, including `[EndpointSummary]`](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/openapi/include-metadata)
- [FastEndpoints: Swagger support](https://fast-endpoints.com/docs/swagger-support)
- [Immediate.Apis: customizing endpoints](https://immediateplatform.dev/docs/Immediate.Apis/customizing-endpoints)
- [FastAPI: description from a docstring](https://fastapi.tiangolo.com/advanced/path-operation-advanced-configuration/). Python's closest equivalent to option A. It can cut the text off at a marker, so developer notes can follow in the same comment.
