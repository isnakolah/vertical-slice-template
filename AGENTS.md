# Agent instructions

- **Issue refinement:** work on one issue at a time. Describe the problem, expected behavior, constraints and verifiable test cases; leave implementation choices to the engineer. Follow [.github/issue-instructions.md](.github/issue-instructions.md).
- **Backend contracts:** write for a backend engineer delivering a client-facing API. Every story and subissue states whether it adds, changes or introduces no endpoint, and specifies the applicable request/response schemas and client-visible behavior. Use precise wording that separates requirements from implementation advice.
- **Tests:** for issue-by-issue refinement, provide documented cases and executable tests unless the user requests a narrower scope. Report what ran, failed or remains unverified. Implement features only when requested, including when test-first coverage is intentionally red.
- **Shared workflow:** keep durable instructions in repository files, in plain language that applies to any agent or editor. Avoid relying on a particular assistant's memory, tools or configuration.
- **Errors are values, now and always:** every failure on a request's path is an `Error` that is returned, never thrown, including failures from code we don't own (EF Core, ASP.NET, SMTP, OAuth providers, `HttpClient`). Wrap a throwing or null-returning API in a small member marked `[ErrorAdapter]` that catches only the exceptions it names and returns each as a specific error, as `FirstOrErrorAsync`, `SaveChangesOrErrorAsync`, `GetStringOrErrorAsync` and `EmailService.SendAsync` do; then call the adapter. Handlers return `Outcome<T, ...>` listing every error they can produce, and handle each error the next statement after deconstructing it. The build enforces this (ET0001–ET0015, see `packages/dotnet/VerticalSlice.Kernel/Errors/README.md`); never suppress those diagnostics to get a build through.
- **Feature keys are constants:** a `[FeatureFlag]` key is a `const` in `Features.<Feature>/FeatureKeys.cs` (`public static partial class FeatureKeys` with one nested class per feature, like `Routes`), never a literal on the request; `ELG024` fails the build otherwise. The value is a stored row, so never change one that has shipped, and never derive it from a class or namespace name. Renaming the constant is fine.

## Change loop

To add a feature or change an endpoint, follow [Add a feature](README.md#add-a-feature) in the root README: it is the one recipe. In short, for every change:

1. `dotnet build`, and fix every `ELG`/`ET` diagnostic it reports.
2. Commit the files the build writes (`*Endpoints.cs`, `EndpointMappings.cs`, `*.Mapping.cs`, `GeneratedMappings.cs`) in the same change.
3. Add a migration when an entity changes. In the template's own repo, which keeps migrations for SQL Server, PostgreSQL and SQLite, use `bash apps/api/scripts/add-migration.sh <Name>`; code that differs by database goes in `#if (UseSqlServer)`-style blocks, built with `dotnet build -p:Database=Postgres` (see `docs/adr/0008-database-choice.md`).
4. Commit the `contracts/openapi/api.json` and `Features/Contract/operations.txt` diffs: building the API rewrites the first and adds each new endpoint to the second (the `ExportOpenApi` target runs `apps/api/scripts/export-openapi.sh`); CI fails when either drifts. It never removes an `operations.txt` line: a removed or renamed operation is a breaking change, and the contract test fails until it's handled per Versioning in the README. On Windows or CI the build skips the export, so run the script by hand there.
5. `dotnet test` from the repo root (first copy `apps/api/tests/VerticalSlice.Api.Tests.Integration/.env.example` to `.env` beside it).

## Where things go

The repo is a monorepo ([Repo map](README.md#repo-map)): deployables in `apps/<app>/`, shared code in `packages/`, agreements in `contracts/`. Apps never reference each other. Code that any app would want unchanged (a new error kind, a pipeline primitive, an HTTP convention) goes in `packages/dotnet/VerticalSlice.Kernel`; code that knows one app's users, data or features stays in that app. A new app follows [Add an app](README.md#add-an-app). Decisions that shape the layout are in `docs/adr/`; add one when a change would surprise a later reader.

[`apps/api/ARCHITECTURE.md`](apps/api/ARCHITECTURE.md) explains the API's architecture and the generated code.
