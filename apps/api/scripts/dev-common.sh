#!/bin/bash

# VerticalSlice API Development Common Functions
# Version: 1.0.0
# Last Updated: 2024-06-18
# Description: Shared functions for development scripts
# Contains: Color output functions, port cleanup, URL checking, etc.

# Where things are, so every script works from any directory.
app_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
project_dir="$app_root/src/VerticalSlice.Api"
compose_file="$app_root/docker-compose.yml"

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Function to print colored output
print_info() {
    echo -e "${BLUE}[INFO]${NC} $1"
}

print_success() {
    echo -e "${GREEN}[SUCCESS]${NC} $1"
}

print_warning() {
    echo -e "${YELLOW}[WARNING]${NC} $1"
}

print_error() {
    echo -e "${RED}[ERROR]${NC} $1"
}

load_env_file() {
    local env_file="$app_root/.env"

    if [ -f "$env_file" ]; then
        set -a
        # shellcheck disable=SC1091
        source "$env_file"
        set +a
    fi
}

# Function to kill process on a specific port
kill_process_on_port() {
    local port="$1"
    
    print_info "Checking for processes on port $port..."
    
    # Find processes listening on the port (both TCP and TCP6)
    local processes=$(lsof -i :$port -t 2>/dev/null)
    
    if [ -z "$processes" ]; then
        print_success "No processes found on port $port"
        return 0
    fi
    
    print_warning "Found processes on port $port:"
    
    # Show detailed information about the processes
    lsof -i :$port 2>/dev/null | while read line; do
        if [[ $line != COMMAND* ]]; then
            print_warning "  $line"
        fi
    done
    
    # Get the process IDs
    local pids=($(echo $processes | tr ' ' '\n' | sort -u))
    
    for pid in "${pids[@]}"; do
        if [ -n "$pid" ]; then
            # Get process info
            local process_info=$(ps -p $pid -o comm= 2>/dev/null)
            
            if [ -n "$process_info" ]; then
                print_warning "Attempting to kill process $pid ($process_info)..."
                
                # Try to kill the process gracefully first
                if kill -TERM $pid 2>/dev/null; then
                    sleep 2
                    
                    # Check if process is still running
                    if kill -0 $pid 2>/dev/null; then
                        print_warning "Process $pid still running, trying SIGKILL..."
                        
                        # Try SIGKILL
                        if kill -KILL $pid 2>/dev/null; then
                            print_success "Process $pid killed with SIGKILL"
                        else
                            # If regular kill fails, try with sudo
                            print_warning "Regular kill failed, trying with sudo..."
                            if sudo kill -KILL $pid 2>/dev/null; then
                                print_success "Process $pid killed with sudo"
                            else
                                print_error "Failed to kill process $pid even with sudo"
                                return 1
                            fi
                        fi
                    else
                        print_success "Process $pid terminated gracefully"
                    fi
                else
                    # If SIGTERM fails, try with sudo
                    print_warning "Regular kill failed, trying with sudo..."
                    if sudo kill -TERM $pid 2>/dev/null; then
                        sleep 2
                        if kill -0 $pid 2>/dev/null; then
                            print_warning "Process $pid still running, trying SIGKILL with sudo..."
                            if sudo kill -KILL $pid 2>/dev/null; then
                                print_success "Process $pid killed with sudo SIGKILL"
                            else
                                print_error "Failed to kill process $pid"
                                return 1
                            fi
                        else
                            print_success "Process $pid terminated gracefully with sudo"
                        fi
                    else
                        print_error "Failed to kill process $pid"
                        return 1
                    fi
                fi
            fi
        fi
    done
    
    # Final check to ensure port is free
    sleep 1
    local remaining_processes=$(lsof -i :$port -t 2>/dev/null)
    if [ -z "$remaining_processes" ]; then
        print_success "Port $port is now free"
        return 0
    else
        print_error "Some processes are still running on port $port"
        return 1
    fi
}

# Function to check if URL is available
check_url_available() {
    local url="$1"
    # Use curl to check if the URL responds with HTTP status 200-399
    curl -s -o /dev/null -w "%{http_code}" --connect-timeout 2 --max-time 5 "$url" | grep -E "^[23][0-9][0-9]$" > /dev/null 2>&1
    return $?
}

# Function to wait for URL to become available with timeout
wait_for_url() {
    local url="$1"
    local timeout="$2"
    local pid="$3"  # Optional: PID to check if process is still running
    local counter=0
    
    print_info "Waiting for application to be ready at $url (timeout: ${timeout}s)..."
    
    while [ $counter -lt $timeout ]; do
        # Check if child process is still running (if PID provided)
        if [ -n "$pid" ] && ! kill -0 $pid 2>/dev/null; then
            print_error "Child process terminated early"
            return 1
        fi
        
        # Check if URL is available
        if check_url_available "$url"; then
            print_success "Application is ready at $url"
            return 0
        fi
        
        # Show progress every 5 seconds
        if [ $((counter % 5)) -eq 0 ] && [ $counter -gt 0 ]; then
            print_info "Still waiting... ($counter/${timeout}s)"
        fi
        
        sleep 1
        counter=$((counter + 1))
    done
    
    print_error "Timeout: URL not available within ${timeout} seconds"
    return 1
}

# dotnet run, watch and ef work on the project in the current directory.
enter_project_directory() {
    cd "$project_dir" || { print_error "No project at $project_dir"; exit 1; }
}

load_env_file

# The database's service in docker-compose.yml, or nothing when the database is a file (SQLite).
#if (UseSqlServer)
database_service=sqlserver
##elif (UsePostgres)
#database_service=postgres
##elif (UseSqlite)
#database_service=
#endif

# Function to start the database container
start_database_container() {
    if [ -z "$database_service" ]; then
        print_info "The database is a file the API creates: no container to start"
        return 0
    fi

    local container="verticalslice-$database_service"
    print_info "Starting the $database_service container..."

    # First try to start existing container by the correct name
    if docker start "$container" > /dev/null 2>&1; then
        print_success "The $database_service container started successfully"
    else
        print_info "Container doesn't exist or failed to start, creating with docker-compose..."
        # If container doesn't exist, create it with docker compose
        if docker compose --env-file "$app_root/.env" -f "$compose_file" up -d "$database_service" > /dev/null 2>&1; then
            print_success "The $database_service container was created and started"
        else
            print_error "Failed to create or start the $database_service container"
            print_info "Please check $compose_file and Docker daemon status"
            return 1
        fi
    fi

    # Wait a moment for container to be ready
    sleep 2

    # Verify the container is running
    if docker ps --filter "name=$container" --filter "status=running" | grep -q "$container"; then
        print_success "The $database_service container is running"
    else
        print_warning "The $database_service container may not be fully ready yet"
    fi
}

# Function to check if Docker daemon is running
check_docker_daemon() {
    docker info > /dev/null 2>&1
    return $?
}

# Function to check if Docker Desktop is installed (macOS)
check_docker_desktop_installed() {
    if [[ "$OSTYPE" == "darwin"* ]]; then
        [ -d "/Applications/Docker.app" ] || [ -d "$HOME/Applications/Docker.app" ]
        return $?
    else
        # For Linux, check if docker is installed
        command -v docker > /dev/null 2>&1
        return $?
    fi
}

# Function to start Docker Desktop on macOS
start_docker_desktop() {
    if [[ "$OSTYPE" == "darwin"* ]]; then
        if ! check_docker_desktop_installed; then
            print_error "Docker Desktop is not installed"
            print_error "Please install Docker Desktop from: https://www.docker.com/products/docker-desktop"
            exit 1
        fi
        
        print_info "Starting Docker Desktop..."
        open -a Docker
        
        # Wait for Docker to start (up to 120 seconds)
        local counter=0
        while ! check_docker_daemon && [ $counter -lt 120 ]; do
            if [ $((counter % 10)) -eq 0 ]; then
                print_info "Waiting for Docker Desktop to start... ($((counter + 1))/120)"
            fi
            sleep 1
            counter=$((counter + 1))
        done
        
        if check_docker_daemon; then
            print_success "Docker Desktop started successfully"
        else
            print_error "Docker Desktop failed to start within 120 seconds"
            print_error "Please check Docker Desktop manually and try again"
            exit 1
        fi
    else
        print_error "Docker daemon is not running"
        print_info "Try starting Docker with:"
        print_info "  sudo systemctl start docker"
        print_info "Or if using Docker Desktop on Linux:"
        print_info "  systemctl --user start docker-desktop"
        exit 1
    fi
}

# Function to ensure Docker is running
ensure_docker_running_common() {
    print_info "Checking Docker daemon status..."
    
    if ! check_docker_daemon; then
        print_warning "Docker daemon is not running"
        start_docker_desktop
    else
        print_success "Docker daemon is running"
    fi
}

# Function to extract URL from log content
extract_url_from_logs() {
    local log_file="$1"
    local url_var_name="$2"  # Name of variable to store extracted URL
    
    # Look for "Now listening on:" pattern in the log file
    if [ -f "$log_file" ]; then
        # Extract HTTPS URL first (preferred), then HTTP if no HTTPS found
        local https_url=$(grep -o "Now listening on: https://[^[:space:]]*" "$log_file" | head -1 | sed 's/Now listening on: //')
        local http_url=$(grep -o "Now listening on: http://[^[:space:]]*" "$log_file" | head -1 | sed 's/Now listening on: //')
        
        if [ -n "$https_url" ]; then
            eval "$url_var_name=\"$https_url\""
            print_success "Found HTTPS URL: $https_url"
            return 0
        elif [ -n "$http_url" ]; then
            eval "$url_var_name=\"$http_url\""
            print_success "Found HTTP URL: $http_url"
            return 0
        fi
    fi
    return 1
}

# Function to cleanup temporary files
cleanup_temp_files() {
    local temp_files=("$@")
    for file in "${temp_files[@]}"; do
        if [ -f "$file" ]; then
            rm -f "$file"
        fi
    done
}

# Function to setup signal handlers for cleanup
setup_signal_handlers() {
    local cleanup_function="$1"
    trap "$cleanup_function INT" INT
    trap "$cleanup_function TERM" TERM
}
