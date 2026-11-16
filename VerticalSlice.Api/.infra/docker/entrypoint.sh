#!/bin/bash
set -e

# Extract connection details from connection string or use defaults
SQL_SERVER_HOST=${SQL_SERVER_HOST:-"sqlserver"}
SQL_SERVER_USER=${SQL_SERVER_USER:-"sa"}

# Extract password from environment variables
if [ -n "$SA_PASSWORD" ]; then
    SQL_SERVER_PASSWORD="$SA_PASSWORD"
else
    # Try to extract password from connection string if available
    if [ -n "$ConnectionStrings__DefaultConnection" ]; then
        SQL_SERVER_PASSWORD=$(echo "$ConnectionStrings__DefaultConnection" | grep -oP 'Password=\K[^;]*' || echo "")
    fi
fi

# Export environment variables for wait-for-sql.sh
export SQL_SERVER_HOST
export SQL_SERVER_USER
export SQL_SERVER_PASSWORD
export PATH="$PATH:/opt/mssql-tools18/bin"

echo "Waiting for SQL Server to accept connections..."

# Use the wait-for-sql.sh utility
if ! /usr/local/bin/wait-for-sql.sh; then
    echo "ERROR: Failed to connect to SQL Server"
    exit 1
fi

# Note: Database migrations have been run externally
echo "Database is ready for use (migrations applied externally)"

# Start the API
echo "Starting VerticalSlice API..."
exec dotnet VerticalSlice.Api.dll

