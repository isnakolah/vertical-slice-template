# 0001: Monorepo layout

**Status:** accepted

## Context

The template started as one API project with its tooling beside it at the root. The products built from it grow a web frontend, a BFF or a second service. With the old layout each of those would either sit awkwardly beside the API's files at the root or start a second repository, and code shared between them would have to live inside one app.

## Decision

- `apps/<app>/` holds each deployable: `src/`, `tests/`, its `docker/`, its `scripts/` and its docs. Adding an app moves nothing that exists.
- `packages/<toolchain>/` holds shared code that's never deployed by itself (`packages/dotnet/` today, `packages/ts/` when a JavaScript app arrives).
- `contracts/` holds what apps agree on (OpenAPI documents and the rules they follow).
- `infra/`, `tools/` and `docs/` hold the repo-wide rest. `postman/` stays at the root because Postman's Git sync expects it there.
- Toolchains are declared once at the root: `global.json`, `Directory.Build.props`, `Directory.Packages.props` (central package versions) and `VerticalSlice.slnx`.
- Apps never reference each other. They share code through `packages/` and talk through `contracts/`.
- Each app has its own CI workflow, filtered to its paths and the shared ones.

## Consequences

- A second app is a new folder and a copied workflow; see [Add an app](../../README.md#add-an-app).
- Paths are longer, and a script must find the repo root instead of assuming its working directory. The scripts work from any directory.
- Docker builds use the repo root as their context so an image can include `packages/`. `.dockerignore` keeps everything else out.
- A path-filtered workflow doesn't run, and so never reports, when a pull request touches none of its paths. A branch protection rule that requires its checks has to allow for that.
