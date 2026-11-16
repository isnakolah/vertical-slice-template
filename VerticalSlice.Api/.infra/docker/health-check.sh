#!/bin/bash

# Health check script for the application
# This script verifies that the application is running and responding correctly

set -e

# Default values
HOST=${HEALTH_CHECK_HOST:-"localhost"}
PORT=${HEALTH_CHECK_PORT:-"8080"}
ENDPOINT=${HEALTH_CHECK_ENDPOINT:-"/health"}
TIMEOUT=${HEALTH_CHECK_TIMEOUT:-"10"}

# Function to check if the application is healthy
check_health() {
    local url="http://${HOST}:${PORT}${ENDPOINT}"
    
    echo "Checking health at: $url"
    
    # Use curl to check the health endpoint
    if curl -f -s --max-time "$TIMEOUT" "$url" > /dev/null 2>&1; then
        echo "✅ Health check passed"
        exit 0
    else
        echo "❌ Health check failed"
        exit 1
    fi
}

# Main execution
echo "Starting health check..."
check_health

