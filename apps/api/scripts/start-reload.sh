#!/bin/bash

# VerticalSlice API Manual Reload Script
# Version: 1.0.0
# Description: Runs the .NET application with manual reload capability
# Usage: ./scripts/start-reload.sh
# Controls: Press Ctrl+R to reload, Ctrl+C to exit

# Exit on any error
set -e

# Source common functions
source "$(dirname "$0")/dev-common.sh"

# Configuration
APP_PORT=57293
APP_URL="http://localhost:$APP_PORT"
APP_PID=""
TEMP_LOG_FILE=""

# Function to cleanup resources
cleanup() {
    print_info "Cleaning up..."
    
    # Kill the application process if it's running
    if [ -n "$APP_PID" ] && kill -0 "$APP_PID" 2>/dev/null; then
        print_info "Stopping application (PID: $APP_PID)..."
        kill -TERM "$APP_PID" 2>/dev/null || true
        
        # Wait a moment for graceful shutdown
        sleep 2
        
        # Force kill if still running
        if kill -0 "$APP_PID" 2>/dev/null; then
            print_warning "Process still running, force killing..."
            kill -KILL "$APP_PID" 2>/dev/null || true
        fi
    fi
    
    # Clean up any remaining processes on the port
    kill_process_on_port "$APP_PORT"
    
    # Clean up temporary files
    if [ -n "$TEMP_LOG_FILE" ] && [ -f "$TEMP_LOG_FILE" ]; then
        rm -f "$TEMP_LOG_FILE"
    fi
    
    print_success "Cleanup completed"
    exit 0
}

# Function to start the application
start_app() {
    print_info "Starting application on port $APP_PORT..."
    
    # Create temporary log file
    TEMP_LOG_FILE=$(mktemp)
    
    # Start the application in background and capture its PID
    dotnet run --urls "$APP_URL" > "$TEMP_LOG_FILE" 2>&1 &
    APP_PID=$!
    
    print_success "Application started with PID: $APP_PID"
    
    # Wait a moment for the application to start
    sleep 2
    
    # Check if the process is still running
    if ! kill -0 "$APP_PID" 2>/dev/null; then
        print_error "Application failed to start. Check the logs:"
        if [ -f "$TEMP_LOG_FILE" ]; then
            cat "$TEMP_LOG_FILE"
        fi
        exit 1
    fi
    
    print_success "Application is running at $APP_URL"
}

# Function to restart the application
restart_app() {
    print_warning "Restarting ..."
    
    # Kill the current application process
    if [ -n "$APP_PID" ] && kill -0 "$APP_PID" 2>/dev/null; then
        print_info "Stopping current application (PID: $APP_PID)..."
        kill -TERM "$APP_PID" 2>/dev/null || true
        
        # Wait for graceful shutdown
        sleep 2
        
        # Force kill if still running
        if kill -0 "$APP_PID" 2>/dev/null; then
            print_warning "Process still running, force killing..."
            kill -KILL "$APP_PID" 2>/dev/null || true
        fi
    fi
    
    # Kill any processes on the port
    kill_process_on_port "$APP_PORT"
    
    # Start the application again
    start_app
}

# Setup signal handlers for cleanup
trap cleanup INT TERM

# Check if we're in the correct directory
enter_project_directory

# Ensure Docker is running (for the database container)
ensure_docker_running_common

# Start the database container
start_database_container

# Initial application start
start_app

# Display usage instructions
echo ""
print_success "Manual reload server is running!"
print_info "Press Ctrl+R to reload, Ctrl+C to exit"
echo ""

# Main keystroke reading loop
while true; do
    read -rsn1 key
    if [[ $key == $'\x12' ]]; then  # Ctrl+R = ASCII 18
        restart_app
        print_info "Press Ctrl+R to reload, Ctrl+C to exit"
    fi
done

