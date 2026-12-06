#!/bin/bash
set -e

# Default values for SQL Server connection
SQL_SERVER_HOST=${SQL_SERVER_HOST:-"sqlserver"}
SQL_SERVER_USER=${SQL_SERVER_USER:-"sa"}
SQL_SERVER_PASSWORD=${SQL_SERVER_PASSWORD:-""}
MAX_WAIT_TIME=${MAX_WAIT_TIME:-60}
RETRY_INTERVAL=${RETRY_INTERVAL:-2}

echo "Waiting for SQL Server at $SQL_SERVER_HOST to accept connections..."

# Function to test SQL Server connection using sqlcmd
wait_for_sql_server() {
    local counter=0
    local max_retries=$((MAX_WAIT_TIME / RETRY_INTERVAL))
    
    while [ $counter -lt $max_retries ]; do
        # Try to connect using sqlcmd and execute a simple query
        # Use -C for trust server certificate (required for mssql-tools18)
        if sqlcmd -S "$SQL_SERVER_HOST" -U "$SQL_SERVER_USER" -P "$SQL_SERVER_PASSWORD" -Q "SELECT 1" -b -t 5 -C > /dev/null 2>&1; then
            echo "SQL Server is ready and accepting connections!"
            return 0
        fi
        
        counter=$((counter + 1))
        elapsed_time=$((counter * RETRY_INTERVAL))
        echo "SQL Server is not ready yet... waiting ($elapsed_time/${MAX_WAIT_TIME}s)"
        sleep $RETRY_INTERVAL
    done
    
    echo "ERROR: SQL Server at $SQL_SERVER_HOST is not accepting connections after $MAX_WAIT_TIME seconds"
    return 1
}

# Wait for SQL Server to become available
if wait_for_sql_server; then
    echo "Successfully connected to SQL Server!"
    exit 0
else
    echo "Failed to connect to SQL Server within the timeout period"
    exit 1
fi

