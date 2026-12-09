# Docker

- **Dockerfile**: multi-stage build of the API. The build context is the **repo root**, because the API builds against the shared projects in `packages/dotnet` and the repo-wide `Directory.Build.props` and `Directory.Packages.props`.
- The image starts the API directly, and the API applies the migrations at startup. The compose file starts it once the database's health check passes.
- **health-check.sh**: curls `/health`.

The compose file lives at `apps/api/docker-compose.yml` and starts the API, its database (none for SQLite, whose file is kept in a volume), Seq and Redis. It reads its variables from `apps/api/.env`, the same file `dotnet run` loads:

```bash
cd apps/api
cp .env.example .env   # then fill in the secrets
docker compose up -d --build
```

To build the image on its own, from the repo root:

```bash
docker build -f apps/api/docker/Dockerfile -t verticalslice-api .
```
