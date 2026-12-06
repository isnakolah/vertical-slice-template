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

# Install necessary packages for SQL Server connection testing
# Install curl for health checks and SQL Server command-line tools
RUN apt-get update && apt-get install -y \
    curl \
    gnupg \
    && curl https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor -o /usr/share/keyrings/microsoft-prod.gpg \
    && curl https://packages.microsoft.com/config/debian/12/prod.list | tee /etc/apt/sources.list.d/mssql-release.list \
    && apt-get update \
    && ACCEPT_EULA=Y apt-get install -y mssql-tools18 unixodbc-dev \
    && rm -rf /var/lib/apt/lists/* \
    && echo 'export PATH="$PATH:/opt/mssql-tools18/bin"' >> ~/.bashrc

# Copy published application
COPY --from=build /app/publish .

# Copy entrypoint script and wait-for-sql utility
COPY apps/api/docker/entrypoint.sh /entrypoint.sh
COPY apps/api/docker/wait-for-sql.sh /usr/local/bin/wait-for-sql.sh
RUN chmod +x /entrypoint.sh && chmod +x /usr/local/bin/wait-for-sql.sh

# Set the entrypoint
ENTRYPOINT ["/entrypoint.sh"]
