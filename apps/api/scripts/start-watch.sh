#!/bin/bash

# VerticalSlice API Watch Script
# Version: 1.0.0
# Description: Start the application with file watching and hot reload

# Source common development functions
source "$(dirname "${BASH_SOURCE[0]}")/dev-common.sh"

DB_MODE=${VERTICALSLICE_DEV_DB_MODE:-docker}
DB_PROVIDER=${VERTICALSLICE_DEV_DB_PROVIDER:-${DevDatabase__Provider:-$database_service}}
APP_URLS=${VERTICALSLICE_DEV_URLS:-https://localhost:57293}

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

print_info "Building and starting the application with file watching..."

# Check and kill any processes on port 57293 before starting
kill_process_on_port 57293
if [ $? -ne 0 ]; then
    print_error "Failed to free port 57293, cannot start application"
    exit 1
fi

# Global variable to track the child process PID
APP_PID=0

# Signal handler to properly terminate the watch process
cleanup_handler() {
    print_info "Received termination signal, shutting down gracefully..."
    
    if [ $APP_PID -ne 0 ]; then
        # Send SIGTERM to the process group to ensure all child processes are terminated
        kill -TERM -$APP_PID 2>/dev/null || true
        
        # Give it a moment to terminate gracefully
        sleep 2
        
        # Check if the process is still running and force kill if necessary
        if kill -0 $APP_PID 2>/dev/null; then
            print_warning "Process still running, sending SIGKILL..."
            kill -KILL -$APP_PID 2>/dev/null || true
        fi
        
        # Wait for the process to finish
        wait $APP_PID 2>/dev/null || true
    fi
    
    # Clean up any remaining processes on the port
    kill_process_on_port 57293 >/dev/null 2>&1 || true
    
    print_success "Cleanup completed"
    exit 0
}

# Set up signal trapping
trap cleanup_handler INT TERM

# Create a new process group for the dotnet watch command
set -m

print_success "Starting application with file watching enabled..."
print_info "Hot reload is active - changes to .cs files will automatically rebuild and restart"
print_info "Use Ctrl+R to manually restart, Ctrl+C to stop"
echo ""

# Run the dotnet application with watch in a new process group
if [ "$DB_MODE" = "local" ]; then
    DOTNET_WATCH_RESTART_ON_RUDE_EDIT=true dotnet watch run --no-launch-profile --urls "${APP_URLS}" &
else
    DOTNET_WATCH_RESTART_ON_RUDE_EDIT=true dotnet watch run --urls "${APP_URLS}" &
fi
APP_PID=$!

# Wait for the child process to complete
wait $APP_PID
APP_EXIT_CODE=$?

# Check if the application exited successfully
if [ $APP_EXIT_CODE -eq 0 ]; then
    print_success "Application completed successfully"
else
    print_error "Application failed or was terminated (exit code: $APP_EXIT_CODE)"
fi

exit $APP_EXIT_CODE
