using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261207065800_FeatureFlagSnapshot : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_FeatureOverride_FeatureId_Scope_OrganizationId_UserId",
            table: "FeatureOverride");

        migrationBuilder.DropIndex(
            name: "IX_FeatureOverride_Lookup",
            table: "FeatureOverride");

        migrationBuilder.CreateTable(
            name: "FeatureConfigurationVersion",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                Token = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeatureConfigurationVersion", x => x.Id);
            });

        migrationBuilder.InsertData(
            table: "FeatureConfigurationVersion",
            columns: new[] { "Id", "Token" },
            values: new object[] { 1, new Guid("00000000-0000-0000-0000-000000000000") });

        // Before the unique index: the rows it would refuse. Each step soft-deletes rather than deletes, so what was
        // removed stays readable, and moves the row's version on, as every save does.

        // 1. The overrides sign-up seeded for each new organization's admin, one per enabled feature, that only repeat
        //    the feature's own state. The feature's state already applies to every organization without one.
        migrationBuilder.Sql("""
            UPDATE o
            SET o.IsDeleted = 1, o.DeletedOn = SYSUTCDATETIME(), o.Version = o.Version + 1
            FROM FeatureOverride o
            JOIN Feature f ON f.Id = o.FeatureId
            WHERE o.IsDeleted = 0
              AND o.Scope = 'Organization'
              AND o.UserId IS NOT NULL
              AND o.IsEnabled = f.IsEnabled
              AND o.EndsOnUtc IS NULL;
            """);

        // 2. The organization overrides left say something: they're kept, for the organization rather than its admin.
        migrationBuilder.Sql("""
            UPDATE FeatureOverride
            SET UserId = NULL, Version = Version + 1
            WHERE IsDeleted = 0
              AND Scope = 'Organization'
              AND UserId IS NOT NULL;
            """);

        // 3. One override per target: the latest saved is kept. PARTITION BY groups NULLs together, as the index does.
        migrationBuilder.Sql("""
            WITH ranked AS (
                SELECT IsDeleted, DeletedOn, Version,
                       ROW_NUMBER() OVER (
                           PARTITION BY FeatureId, Scope, OrganizationId, UserId
                           ORDER BY COALESCE(LastUpdatedOn, CreatedOn) DESC, Id DESC) AS Position
                FROM FeatureOverride
                WHERE IsDeleted = 0
            )
            UPDATE ranked
            SET IsDeleted = 1, DeletedOn = SYSUTCDATETIME(), Version = Version + 1
            WHERE Position > 1;
            """);

        // The flags changed, so every running server reloads them at its next poll.
        migrationBuilder.Sql("UPDATE FeatureConfigurationVersion SET Token = NEWID() WHERE Id = 1;");

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_FeatureId_Scope_OrganizationId_UserId",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "Scope", "OrganizationId", "UserId" },
            unique: true,
            filter: "[IsDeleted] = 0");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The schema only. The overrides Up soft-deleted or moved stay as they are: the old schema accepts them, and
        // putting back an admin's UserId would bring back the confusion Up removed.
        migrationBuilder.DropTable(
            name: "FeatureConfigurationVersion");

        migrationBuilder.DropIndex(
            name: "IX_FeatureOverride_FeatureId_Scope_OrganizationId_UserId",
            table: "FeatureOverride");

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_FeatureId_Scope_OrganizationId_UserId",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "Scope", "OrganizationId", "UserId" },
            unique: true,
            filter: "[OrganizationId] IS NOT NULL AND [UserId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_Lookup",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "Scope", "OrganizationId", "UserId" })
            .Annotation("SqlServer:Include", new[] { "IsEnabled", "StartsOnUtc", "EndsOnUtc", "IsDeleted" });
    }
}
