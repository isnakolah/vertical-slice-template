# Docker

- **Dockerfile**: multi-stage build of the API. The build context is the **solution root**, because the API project references `VerticalSlice.Api.Generator` and `VerticalSlice.Api.EndpointWriter`.
- **entrypoint.sh**: waits for SQL Server (`wait-for-sql.sh`), then starts the API. The API applies migrations at startup.
- **health-check.sh**: curls `/health`.

The compose file lives at `VerticalSlice.Api/docker-compose.yml` and starts the API, SQL Server, Seq and Redis:

```bash
cd VerticalSlice.Api
cp .env.example .env   # then fill in the secrets
docker compose up -d --build
```

To build the image on its own, from the solution root:

```bash
docker build -f VerticalSlice.Api/.infra/docker/Dockerfile -t verticalslice-api .
```
