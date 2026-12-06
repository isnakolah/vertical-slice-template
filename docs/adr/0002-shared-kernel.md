# 0002: A shared kernel, and generated code in each app's namespace

**Status:** accepted

## Context

The API's `Common/` mixed two kinds of code: what any app built on the template needs (errors as values, the request pipeline contracts, validation, HTTP and OpenAPI conventions, strongly typed IDs) and what only this API has (its users, its database, its caching). The generator assumed one app and wrote everything into `VerticalSlice.Api`. A BFF beside the API couldn't reuse either.

## Decision

- `packages/dotnet/VerticalSlice.Kernel` holds the first kind. It depends on ASP.NET Core, Swashbuckle and Hashids, and **not** on EF Core: an app that has no database can take it as is.
- The test for where code goes: if a second app would want it unchanged, it's kernel; if it knows about one app's users, data or features, it stays in that app's `Common/`.
- Code moves into the kernel when a second app needs it, not before.
- `packages/dotnet/VerticalSlice.Build/VerticalSlice.App.targets` is the one import that makes a project an app: it references the kernel, the generator (as an analyzer) and the endpoint writer, and runs the writer before compile.
- The generator tells the kernel apart by the type it declares (`VerticalSlice.Kernel.Error`). In the kernel it writes only the `Outcome<...>`/`Errors<...>` unions. In an app it writes registrations, pipelines, validators and the feature manifest in the app's `RootNamespace`.
- Kernel services are registered by `AddVerticalSliceKernel()`, and the OpenAPI conventions by `SwaggerGenOptions.AddVerticalSliceContract()`, so an app can't half-wire them.

## Consequences

- Some members that were `internal` are now `public` because generated app code calls them. Those are marked `[EditorBrowsable(Never)]`.
- The analyzers recognise EF Core by shape (a type deriving from `DbContext`, or an interface in a project that uses EF Core), not by an app's type name.
- `SecondAppTests` compiles an in-memory app in another namespace against the real kernel and generator, and fails if the generator leaks the API's namespace or copies the kernel's unions.
