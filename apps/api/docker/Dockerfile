# Use the official .NET 10 SDK image to build the app.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# The build context is the solution root (see docker-compose.yml).
# Copy project files and restore as distinct layers.
COPY global.json ./
COPY VerticalSlice.Api/VerticalSlice.Api.csproj VerticalSlice.Api/
COPY VerticalSlice.Api.Generator/VerticalSlice.Api.Generator.csproj VerticalSlice.Api.Generator/
COPY VerticalSlice.Api.EndpointWriter/VerticalSlice.Api.EndpointWriter.csproj VerticalSlice.Api.EndpointWriter/
RUN dotnet restore VerticalSlice.Api/VerticalSlice.Api.csproj

# Copy the remaining source code and build the app.
COPY VerticalSlice.Api/ VerticalSlice.Api/
COPY VerticalSlice.Api.Generator/ VerticalSlice.Api.Generator/
COPY VerticalSlice.Api.EndpointWriter/ VerticalSlice.Api.EndpointWriter/
RUN dotnet publish VerticalSlice.Api/VerticalSlice.Api.csproj -c Release -o /app/publish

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
COPY VerticalSlice.Api/.infra/docker/entrypoint.sh /entrypoint.sh
COPY VerticalSlice.Api/.infra/docker/wait-for-sql.sh /usr/local/bin/wait-for-sql.sh
RUN chmod +x /entrypoint.sh && chmod +x /usr/local/bin/wait-for-sql.sh

# Set the entrypoint
ENTRYPOINT ["/entrypoint.sh"]
