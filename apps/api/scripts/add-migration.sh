#!/usr/bin/env bash

# Adds the migration <Name> for each database the template offers: SqlServer, Postgres and Sqlite, or those named.
#   bash apps/api/scripts/add-migration.sh <Name> [Database...]
#
# For the template's own repo only. An app made with `dotnet new vertical-slice` has one database, and adds a migration
# with `dotnet ef migrations add <Name>` from apps/api/src/VerticalSlice.Api.
#
# Each database keeps its migrations and model snapshot in Common/Persistence/Migrations/<Database>. dotnet ef finds an
# existing snapshot by its file name anywhere in the project, and would overwrite another database's, so the others are
# hidden while each one is written.

set -euo pipefail

name=${1:?usage: add-migration.sh <Name> [Database...]}
shift

if [ $# -gt 0 ]; then
    databases=("$@")
else
    databases=(SqlServer Postgres Sqlite)
fi

project_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")/../src/VerticalSlice.Api" && pwd)"
migrations="$project_dir/Common/Persistence/Migrations"
snapshot=ApplicationDbContextModelSnapshot.cs
hidden=()

restore() {
    for file in "${hidden[@]+"${hidden[@]}"}"; do
        mv "$file.hidden" "$file"
    done
    hidden=()
}
trap restore EXIT

for database in "${databases[@]}"; do
    case $database in
        SqlServer) connection="Server=unused" ;;
        Postgres) connection="Host=unused" ;;
        Sqlite) connection="Data Source=unused.db" ;;
        *) echo "Unknown database '$database': it must be SqlServer, Postgres or Sqlite." >&2; exit 1 ;;
    esac

    for file in "$migrations"/*/"$snapshot"; do
        if [ -e "$file" ] && [ "$file" != "$migrations/$database/$snapshot" ]; then
            mv "$file" "$file.hidden"
            hidden+=("$file")
        fi
    done

    echo "== $database"
    # Nothing connects: the connection string only has to be one the provider can read. DevDatabase__Provider keeps a
    # .env that asks for the in-memory database from turning the provider off.
    (cd "$project_dir" && Database=$database DevDatabase__Provider=$database ConnectionStrings__DefaultConnection="$connection" \
        dotnet ef migrations add "$name" \
            --output-dir "Common/Persistence/Migrations/$database" \
            --namespace VerticalSlice.Api.Common.Persistence.Migrations)

    # A database's first migration writes its snapshot to a folder named for the namespace.
    stray="$project_dir/VerticalSlice/Api/Common/Persistence/Migrations/$snapshot"
    if [ -e "$stray" ]; then
        mv "$stray" "$migrations/$database/$snapshot"
        rm -r "$project_dir/VerticalSlice"
    fi

    restore
done
