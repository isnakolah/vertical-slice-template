# Agent instructions

- **Issue refinement:** work on one issue at a time. Describe the problem, expected behavior, constraints and verifiable test cases; leave implementation choices to the engineer. Follow [.github/issue-instructions.md](.github/issue-instructions.md).
- **Backend contracts:** write for a backend engineer delivering a client-facing API. Every story and subissue states whether it adds, changes or introduces no endpoint, and specifies the applicable request/response schemas and client-visible behavior. Use precise wording that separates requirements from implementation advice.
- **Tests:** for issue-by-issue refinement, provide documented cases and executable tests unless the user requests a narrower scope. Report what ran, failed or remains unverified. Implement features only when requested, including when test-first coverage is intentionally red.
- **Shared workflow:** keep durable instructions in repository files, in plain language that applies to any agent or editor. Avoid relying on a particular assistant's memory, tools or configuration.
- **Errors are values, now and always:** every failure on a request's path is an `Error` that is returned, never thrown, including failures from code we don't own (EF Core, ASP.NET, SMTP, OAuth providers, `HttpClient`). Wrap a throwing or null-returning API in a small member marked `[ErrorAdapter]` that catches only the exceptions it names and returns each as a specific error, as `FirstOrErrorAsync`, `SaveChangesOrErrorAsync` and `EmailService.SendAsync` do; then call the adapter. Handlers return `Outcome<T, ...>` listing every error they can produce, and handle each error the next statement after deconstructing it. The build enforces this (ET0001–ET0014, see `VerticalSlice.Api/Common/Errors/README.md`); never suppress those diagnostics to get a build through.

## Change loop

To add a feature or change an endpoint, follow [Add a feature](README.md#add-a-feature) in the root README: it is the one recipe. In short, for every change:

1. `dotnet build`, and fix every `ELG`/`ET` diagnostic it reports.
2. Commit the files the build writes (`*Endpoints.cs`, `EndpointMappings.cs`, `*.Mapping.cs`, `GeneratedMappings.cs`) in the same change.
3. Add a migration when an entity changes, and a line in `Features/Contract/operations.txt` for each new endpoint.
4. `dotnet test` from the solution root (first copy `VerticalSlice.Api.Tests.Integration/.env.example` to `.env`).

[`VerticalSlice.Api/ARCHITECTURE.md`](VerticalSlice.Api/ARCHITECTURE.md) explains the architecture and the generated code.
