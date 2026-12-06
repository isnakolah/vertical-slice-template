#!/bin/bash

# Drops the development database. The app applies the migrations to a fresh one when it next starts.
# Migrations are committed and checked against the model by a test: add one with
#   dotnet ef migrations add <Name> --output-dir Common/Persistence/Migrations

source "$(dirname "${BASH_SOURCE[0]}")/dev-common.sh"

enter_project_directory

print_info "Dropping the development database..."

if dotnet ef database drop --force; then
    print_success "Database dropped. Run scripts/start-app.sh to recreate it."
else
    print_error "Failed to drop the database"
    exit 1
fi
