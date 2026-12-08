# .NET packages

Shared by every .NET app under `apps/`. Never deployed by themselves.

| Project | What it is |
|---|---|
| [`VerticalSlice.Kernel`](VerticalSlice.Kernel) | What every app needs and no app owns: errors as values ([guide](VerticalSlice.Kernel/Errors/README.md)), the request pipeline contracts, validation ([guide](VerticalSlice.Kernel/Validation/README.md)), HTTP and OpenAPI conventions, strongly typed IDs. No EF Core. |
| [`VerticalSlice.Generator`](VerticalSlice.Generator) | Roslyn analyzers (`ET`, `ELG`) and source generators. In the kernel it writes the `Outcome`/`Errors` unions; in an app, its registrations, pipelines and validators, in the app's root namespace. netstandard2.0, Roslyn 4.8. [Internals guide](VerticalSlice.Generator/README.md). |
| [`VerticalSlice.EndpointWriter`](VerticalSlice.EndpointWriter) | A build-time tool that writes each feature's endpoint mappings and view model mappings as committed files. |
| `VerticalSlice.Build` | `VerticalSlice.App.targets`: import it at the end of an app's project file to get all of the above. |

What belongs in the kernel: anything a second app would want unchanged. What doesn't: anything that knows about one app's users, data or features. Move code here when a second app needs it, not before. See [ADR 0002](../../docs/adr/0002-shared-kernel.md).
