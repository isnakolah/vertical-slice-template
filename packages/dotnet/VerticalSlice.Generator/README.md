# Generator internals

How `VerticalSlice.Generator` and `VerticalSlice.EndpointWriter` work, for someone about to change them. To *use* them, read the [root README](../../../README.md#add-a-feature) and the [errors guide](../VerticalSlice.Kernel/Errors/README.md) instead. [ADR 0006](../../../docs/adr/0006-owned-generator.md) explains why this code is ours rather than a set of libraries.

## The two halves

| | `VerticalSlice.Generator` | `VerticalSlice.EndpointWriter` |
|---|---|---|
| What it is | A Roslyn source generator and analyzers, loaded by the compiler | A console app that MSBuild runs before `CoreCompile` |
| Output | In-memory generated source (never on disk), plus diagnostics in the build and the IDE | Real files, committed: `Features.<X>/<X>Endpoints.cs`, `EndpointMappings.cs`, `<ViewModel>.Mapping.cs`, `GeneratedMappings.cs` |
| Why that way | The usual way to generate code: it's incremental, and the IDE sees the output | Rider's Endpoints window and plain code navigation don't read generator output, and routes should show up in review |
| Target | netstandard2.0, Roslyn 4.8 (what the compiler loads) | The SDK's .NET, latest Roslyn |

Both compile the shared files `ErrorTypes.cs`, `StepApplicability.cs`, `TypeFacts.cs`, `ValidatedTypes.cs`, `OutcomeArities.cs` and `AppNamespace.cs` (the writer links them), so they agree on what an outcome is and which steps wrap which request. To change how an error or a step is recognised, change it once, there.

`VerticalSlice.Build/VerticalSlice.App.targets` wires both into an app: it references the kernel, loads the generator as an analyzer, and adds the `WriteEndpointMappings` target, which runs the writer with a response file (`obj/EndpointWriter.rsp`).

## Generator: what runs where

[`AppNamespace`](AppNamespace.cs) decides first which side of the kernel a compilation is on:

- **In the kernel** only [`OutcomeArities`](OutcomeArities.cs) runs. It renders `Outcome<T, E1..En>` and `Errors<E1..En>` for 1 to `ErrorTypes.MaxErrors` errors, each `Errors` union with its instance `PassOn<TOutcome>()`, `Replace(...)` (which returns the kernel's `ErrorReplacements`) and `Error`. Raise the limit by changing that one constant.
- **In an app** [`RegistrationsGenerator`](RegistrationsGenerator.cs), the entry point, does the rest, in the app's `RootNamespace`:

| Piece | Writes | Reads |
|---|---|---|
| [`ServiceRegistrationsEmitter`](ServiceRegistrationsEmitter.cs) | `AddGeneratedServices`: handlers, notification handlers, options and services, replacing assembly scanning | `TypeFacts` collected per declared type |
| [`FeatureManifestEmitter`](FeatureManifestEmitter.cs) | The keys of gated requests. They're stored in the `Feature` table, so **the key format must not change** | Same |
| [`PipelinesEmitter`](PipelinesEmitter.cs) | One pipeline class per request: its handler wrapped in the steps `StepApplicability` picks, outermost first. This replaces MediatR | `PipelineModel.Build(compilation)` |
| [`ValidatorsEmitter`](ValidatorsEmitter.cs) and [`ValidatedTypes`](ValidatedTypes.cs) | A validator per request DTO, from its `Rules` and attributes | `ValidatorModel.Build(compilation)` |
| [`StronglyTypedIdsGenerator`](StronglyTypedIdsGenerator.cs) | The body of each `[StrongId] partial record struct`: conversions to and from `Id` and `string`, parsing, and its JSON and type converters | Its own syntax provider |

The type facts flow through a syntax provider, so editing one file re-collects that file's facts only. Pipelines and validators are built from `CompilationProvider`, so they rebuild on every change. That's fine at today's size; if IDE typing slows down, move them to syntax providers first. The models are compared by value (`EquatableArray` in `TypeFacts.cs`) so that an unchanged model doesn't re-emit. **Never put an `ISymbol` in a model:** a symbol never equals one from the previous compilation, so incrementality silently stops.

### Diagnostics the generator reports

| IDs | Where | About |
|---|---|---|
| ELG001–ELG004, ELG006–ELG008 | [`Diagnostics`](Diagnostics.cs) | Registration: missing route attribute, non-public request, a type generated code can't reference, not exactly one handler, an unusable filter or step, a well-known type renamed (update `WellKnownNames`) |
| ELG016 | [`NamingRules`](NamingRules.cs) | `DTO` is written in capitals |
| ELG017–ELG019 | [`ViewModelRules`](ViewModelRules.cs) | View models carry data out and never in |
| ELG020–ELG022 | [`Diagnostics`](Diagnostics.cs) | Feature flags: never on an `IControlPlaneRequest`, a well-formed key, and requests sharing a key agree on it |
| ELG024 | [`FeatureKeyAnalyzer`](FeatureKeyAnalyzer.cs) | A feature flag's key is a `const` in `FeatureKeys`, never a literal. An analyzer, as the generator only sees the key's value |
| ET0001–ET0004, ET0006, ET0015 | [`ErrorHandlingAnalyzer`](ErrorHandlingAnalyzer.cs) | Errors are handled: exhaustive switches, a deconstructed error checked on the next statement, `PassOn` only to an outcome that lists every error |
| ET0007–ET0013 | [`ErrorsAsValuesAnalyzer`](ErrorsAsValuesAnalyzer.cs) | Failure stays a value on a request's path: no `throw`, no `try`, no throwing or null-returning API (EF, `HttpClient`, `IDistributedCache`) outside an `[ErrorAdapter]` |
| ET0014 | [`AccessDeclarationAnalyzer`](AccessDeclarationAnalyzer.cs) | Every routed request says who may call it |

The analyzers are `DiagnosticAnalyzer`s over `IOperation`, not syntax, so they see through `var`, conversions and extension calls. Their shared idea of "on a request's path" is the `Scope` type in `ErrorsAsValuesAnalyzer`; use `IsInAdapter` rather than re-checking attributes. **Never reuse a retired ID** (ET0005 is retired).

## Endpoint writer

[`Program.cs`](../VerticalSlice.EndpointWriter/Program.cs) runs in this order:

1. Read the response file: sources (`-s:`), references (`-r:`), symbols (`-d:`), output paths (`-m:`, `-g:`, `-l:`) and namespace (`-n:`).
2. Parse every source except the files it wrote last time (recognised by their header), because they may refer to types that are gone. Build a compilation. If the kernel's unions aren't among the references, add the text `OutcomeArities` renders.
3. [`EndpointsEmitter`](../VerticalSlice.EndpointWriter/EndpointsEmitter.cs) groups requests by feature and writes one `MapXEndpoints` per feature beside its `Routes.cs`, plus the file that maps them all. For each request:
   - [`RouteConstantReader`](../VerticalSlice.EndpointWriter/RouteConstantReader.cs) finds the route constant.
   - [`EndpointDocsReader`](../VerticalSlice.EndpointWriter/EndpointDocsReader.cs) reads the request's doc comment for `.WithSummary`, `.WithDescription` and `.DescribesParameter`, or the route attribute's text when there's no comment. It turns each `<see cref="..."/>` into what clients call that thing, and reports **ELG025** for text it can't publish. Only the writer can do this: the compiler drops doc comments when a project produces no documentation file, so the generator never sees them.
   - [`ResponseAnalyzer`](../VerticalSlice.EndpointWriter/ResponseAnalyzer.cs) turns the handler's `Outcome<T, ...>` and the `[FailsWith]` of its filters and steps into `.Produces...` calls, one per status. It reports **ELG005** when an error has no status.
4. [`MappingsEmitter`](../VerticalSlice.EndpointWriter/MappingsEmitter.cs) writes `<ViewModel>.Mapping.cs` (an EF-translatable projection plus `From`) and `GeneratedMappings.cs`. **ELG009–ELG015** cover a mapping it can't write: no source member, a bad `Mapping` rule, an unsupported collection, nullability, a type that isn't partial or is nested, a setter the projection can't use.
5. Any error stops the run, including **ELG023** (a feature with no `Features.<X>` folder). **Nothing is written on failure**, so a half-broken build never leaves half-written files. Otherwise it deletes its own files that are no longer produced and rewrites every target, unchanged ones included: the fresh timestamps tell MSBuild the step is up to date, and the stamp file is written last. It lists what it wrote in `-l:` so MSBuild can add new files to `Compile`.

[`TypeNames`](../VerticalSlice.EndpointWriter/TypeNames.cs) shortens `global::` names when the short name still means the same type in that file. That keeps the committed files readable.

## Tests

All in `apps/api/tests/VerticalSlice.Api.Tests.Integration`:

| Folder or file | Covers |
|---|---|
| `Generator/` | `MappingsEmitter`, `EndpointDocsReader`, `NamingRules`, `StepApplicability`, `ViewModelRules`, and `SecondAppTests` (an app with a different root namespace gets its own registrations) |
| `Errors/*AnalyzerTests.cs` | Each ET rule. `ConsumerCompilation` compiles a snippet against the real kernel with the analyzers loaded; a case is a snippet plus the IDs it should report |
| `Errors/ExhaustivenessTests.cs`, `OutcomeTests.cs` | The generated unions: arity, exhaustiveness, `PassOn` |
| `GeneratedRegistrationsTests.cs`, `GeneratedMappingsTests.cs` | The API's actual generated output, read back through the running app's metadata |

Not covered by tests: the writer's process-level behaviour (response-file parsing, write-nothing-on-failure, ELG023). The CI step that fails on drift in the committed files is the safety net. A test that runs `Program` against a temp directory would close the gap.

## Changing it safely

1. Add the failing test first (a snippet in `Errors/` or `Generator/`).
2. Change the code. The generator targets netstandard2.0: the language is the latest (`IsExternalInit` is polyfilled in `TypeFacts.cs`), but the BCL is old, so no `Index`/`Range` on strings and arrays and no newer APIs.
3. Run `dotnet build` from the repo root. The writer regenerates the committed files, and the diff in `*Endpoints.cs` and `*.Mapping.cs` is your change seen from the app.
4. Run `dotnet test`. If a response changed, the build has rewritten `contracts/openapi/api.json`: commit that diff too.
5. When the IDE shows stale generator output, restart its analyzer process. Rider and VS cache the generator assembly; `dotnet build` doesn't.
