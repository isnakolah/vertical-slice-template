# 0006: The generator, endpoint writer and analyzers are our code

**Status:** accepted

## Context

About 6,000 lines in `packages/dotnet/VerticalSlice.Generator` and `VerticalSlice.EndpointWriter` do what libraries usually do here:

- Dependency registration (Scrutor-style scanning).
- Request dispatch and pipeline behaviours (MediatR).
- Validators (FluentValidation).
- Object mapping (Mapster or AutoMapper).
- Strongly typed IDs (StronglyTypedId).
- Endpoint mapping (Carter or FastEndpoints).

On top of that, the `ET` and `ELG` analyzers enforce rules no library offers: errors are values, every error is handled, and every route says who may call it.

A reader seeing this much build-time code will reasonably ask why we don't use the libraries. The trade has three parts:

- **What we get:** every rule is checked at compile time. An unhandled error is a build failure, not a 500. Endpoints and their OpenAPI responses come from the errors a handler declares. There's no reflection at startup, and the app can be trimmed.
- **What it costs:**
  - The code is ours to maintain.
  - It leans on C# preview features (`union`, `closed`, extension blocks) that can still change.
  - Upgrading Roslyn or the language version is our job.
  - A newcomer has to learn how the generator works before they can change it.
- **One more cost:** Rider's Endpoints window doesn't read source generator output, so endpoints come from a separate build step (`VerticalSlice.EndpointWriter`) that writes files we commit. That adds a second moving part.

## Decision

- We keep the generator, the endpoint writer and the analyzers. They're owned code, held to the same standard as the API: reviewed, tested and documented ([internals guide](../../packages/dotnet/VerticalSlice.Generator/README.md)).
- A change to any of them comes with a test in `apps/api/tests/VerticalSlice.Api.Tests.Integration/Generator/` or `Errors/` that fails without the change.
- A diagnostic ID is never reused. A retired one keeps a comment saying so, as ET0005 does.
- A rule an app can't follow is fixed in the generator, never suppressed in the app (see `AGENTS.md`).

## Consequences

- Someone on the team has to understand Roslyn incremental generators and `IOperation` analyzers. The internals guide is the starting point.
- Generator output that is committed (`*Endpoints.cs`, `*.Mapping.cs`, `EndpointMappings.cs`, `GeneratedMappings.cs`) shows up in diffs. Every behaviour change is visible in review, and CI fails if the files drift.
- A preview compiler change can break the build with no app code changing. Pin the SDK in `global.json`, and upgrade it in a change of its own.
- Revisit this decision if:
  - a library covers the compile-time error contract (declared errors to exhaustive handling to OpenAPI responses);
  - `union`/`closed` ship in a shape that makes `OutcomeArities` unnecessary;
  - nobody on the team can review a generator change.

  Replacing a piece (say, validators) with a library is fine whenever that library keeps the build-time checks the piece gives today.
