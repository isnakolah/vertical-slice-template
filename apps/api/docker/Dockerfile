# Use the official .NET 11 SDK image to build the app.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# The build context is the repo root (see apps/api/docker-compose.yml): the app builds against the shared
# packages/dotnet projects and the repo-wide Directory.*.props.
# The shared packages change rarely, so they and the project file are restored as their own layer.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY packages/dotnet/ packages/dotnet/
COPY apps/api/src/VerticalSlice.Api/VerticalSlice.Api.csproj apps/api/src/VerticalSlice.Api/
RUN dotnet restore apps/api/src/VerticalSlice.Api/VerticalSlice.Api.csproj

# Copy the app's source and publish it.
COPY apps/api/src/ apps/api/src/
RUN dotnet publish apps/api/src/VerticalSlice.Api/VerticalSlice.Api.csproj -c Release -o /app/publish

# Build runtime image.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

# curl, for the compose file's health check.
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# Copy published application
COPY --from=build /app/publish .

# The API applies the migrations as it starts. docker-compose.yml starts it once the database answers; elsewhere, start
# it after the database, or let the orchestrator restart it until the database is up.
ENTRYPOINT ["dotnet", "VerticalSlice.Api.dll"]
