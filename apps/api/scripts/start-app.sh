#!/bin/bash

# VerticalSlice API Start Script
# Version: 2.1.0
# Last Updated: 2024-06-18
# Description: Automated script for starting the VerticalSlice API with Docker
# Features: Docker management, database migration, configurable timeouts

# Source common development functions
source "$(dirname "${BASH_SOURCE[0]}")/dev-common.sh"


# Function to show usage
show_usage() {
    echo "Usage: $0 [OPTIONS]"
    echo ""
    echo "This script automatically:"
    echo "  - Starts required services in Docker mode"
    echo "  - Or skips Docker checks in local mode"
    echo "  - Optionally drops the database so startup recreates it"
    echo "  - Runs the .NET application"
    echo ""
    echo "Options:"
    echo "  --new-db, -n       Drop the database; startup recreates it from the migrations"
    echo "  --db-mode MODE     Choose service mode: docker or local"
    echo "  --timeout, -t N    Set URL timeout in seconds (default: 30)"
    echo "  --help, -h         Show this help message"
    echo ""
    echo "Examples:"
    echo "  $0                          # Start with Docker-managed services"
    echo "  $0 --db-mode local          # Start against locally running services"
    echo "  $0 --new-db                 # Start with an empty database"
}

# Parse command line arguments
NEW_DB=false
URL_TIMEOUT=${URL_TIMEOUT:-30}  # Default 30 seconds timeout
DB_MODE=${VERTICALSLICE_DEV_DB_MODE:-docker}
DB_PROVIDER=${VERTICALSLICE_DEV_DB_PROVIDER:-${DevDatabase__Provider:-$database_service}}
APP_URLS=${VERTICALSLICE_DEV_URLS:-https://localhost:57293}

while [[ $# -gt 0 ]]; do
    case $1 in
        --new-db|-n)
            NEW_DB=true
            shift
            ;;
        --db-mode)
            DB_MODE="$2"
            shift 2
            ;;
        --timeout|-t)
            URL_TIMEOUT="$2"
            shift 2
            ;;
        --help|-h)
            show_usage
            exit 0
            ;;
        *)
            print_error "Unknown option: $1"
            show_usage
            exit 1
            ;;
    esac
done

# Check if we're in the right directory
enter_project_directory

case "$DB_MODE" in
    docker)
        print_info "Using Docker-managed development services"
        ensure_docker_running_common
        start_database_container
        ;;
    local)
        print_info "Using locally managed development services"
        print_info "Using database provider: ${DB_PROVIDER:-file}"
        if [ "$DB_PROVIDER" = "inmemory" ]; then
            print_info "Running API with the in-memory development database"
        else
            print_info "Assuming the database and any optional supporting services are already running"
        fi
        if [ -z "${VERTICALSLICE_DEV_URLS:-}" ]; then
            APP_URLS="http://localhost:57293"
        fi
        ;;
    *)
        print_error "Unsupported db mode: $DB_MODE"
        print_error "Expected one of: docker, local"
        exit 1
        ;;
esac

# Drop the database if requested: startup applies the migrations to a fresh one.
if [ "$NEW_DB" = true ]; then
    print_info "Dropping the development database..."

    if dotnet ef database drop --force; then
        print_success "Database dropped. It's recreated from the migrations when the app starts."
    else
        print_error "Failed to drop the database"
        exit 1
    fi
fi

print_info "Building and starting the application..."

# Check and kill any processes on port 57293 before starting
kill_process_on_port 57293
if [ $? -ne 0 ]; then
    print_error "Failed to free port 57293, cannot start application"
    exit 1
fi

# Global variable to track the child process PID
APP_PID=0


# Signal handler to forward signals to child process
cleanup_handler() {
    local signal="$1"
    print_info "Received ${signal}, cleaning up and forwarding to child process..."
    cleanup_temp_files "$APP_LOG_FILE"
    if [ $APP_PID -ne 0 ]; then
        kill -$signal $APP_PID 2>/dev/null
        wait $APP_PID 2>/dev/null
    fi
    exit 0
}

# Trap SIGINT and SIGTERM to forward to child process
trap 'cleanup_handler INT' INT
trap 'cleanup_handler TERM' TERM



# Variables for URL extraction
EXTRACTED_URL=""
APP_LOG_FILE="/tmp/verticalslice_app_output_$$"


# Function to start app and monitor for URL
start_app_with_monitoring() {
    local timeout="$1"
    
    print_info "Starting application and monitoring for URL (timeout: ${timeout}s)..."
    
    # Start dotnet run in background, saving output to file and displaying it
    dotnet run 2>&1 | tee "$APP_LOG_FILE" &
    APP_PID=$!
    
    # Monitor for URL with timeout
    local counter=0
    while [ $counter -lt $timeout ]; do
        # Check if process is still running
        if ! kill -0 $APP_PID 2>/dev/null; then
            print_error "Application process terminated early"
            return 1
        fi
        
        # Try to extract URL from logs
        if extract_url_from_logs "$APP_LOG_FILE" EXTRACTED_URL; then
            return 0
        fi
        
        # Show progress every 5 seconds
        if [ $((counter % 5)) -eq 0 ] && [ $counter -gt 0 ]; then
            print_info "Still waiting for URL... ($counter/${timeout}s)"
        fi
        
        sleep 1
        counter=$((counter + 1))
    done
    
    print_error "Timeout: No application URL found within ${timeout} seconds"
    return 1
}


# Run the dotnet application with HTTPS URL override
print_info "Starting application at ${APP_URLS}..."
if [ "$DB_MODE" = "local" ]; then
    dotnet run --no-launch-profile --urls "${APP_URLS}"
else
    dotnet run --urls "${APP_URLS}"
fi
APP_EXIT_CODE=$?

# Cleanup temporary files
cleanup_temp_files "$APP_LOG_FILE"

# Check if the application started successfully
if [ $APP_EXIT_CODE -eq 0 ]; then
    print_success "Application completed successfully"
else
    print_error "Application failed to start or exited with error"
    exit 1
fi
