# Docker

- **Dockerfile**: multi-stage build of the API. The build context is the **repo root**, because the API builds against the shared projects in `packages/dotnet` and the repo-wide `Directory.Build.props` and `Directory.Packages.props`.
- **entrypoint.sh**: waits for SQL Server (`wait-for-sql.sh`), then starts the API. The API applies migrations at startup.
- **health-check.sh**: curls `/health`.

The compose file lives at `apps/api/docker-compose.yml` and starts the API, SQL Server, Seq and Redis. It reads its variables from `apps/api/.env`, the same file `dotnet run` loads:

```bash
cd apps/api
cp .env.example .env   # then fill in the secrets
docker compose up -d --build
```

To build the image on its own, from the repo root:

```bash
docker build -f apps/api/docker/Dockerfile -t verticalslice-api .
```
