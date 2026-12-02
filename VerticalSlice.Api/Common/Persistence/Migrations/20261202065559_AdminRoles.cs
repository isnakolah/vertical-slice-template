using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class AdminRoles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsAdmin",
            table: "OrganizationUser",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsSystemAdmin",
            table: "ApplicationUser",
            type: "bit",
            nullable: false,
            defaultValue: false);

        // Until now an organization's admin was its first member, whoever created it, and nothing stored that. Their
        // organization would be left with no admin otherwise. Nobody is made a system admin: grant-system-admin does that.
        // In EXEC, so a generated script compiles: SQL Server checks a batch's columns before its ALTER TABLE has run.
        migrationBuilder.Sql(
            """
            EXEC(N'
                WITH Members AS (
                    SELECT IsAdmin, ROW_NUMBER() OVER (PARTITION BY OrganizationId ORDER BY CreatedOn, Id) AS Position
                    FROM OrganizationUser
                    WHERE IsDeleted = 0 AND Status = N''Active''
                )
                UPDATE Members SET IsAdmin = 1 WHERE Position = 1;
            ');
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsAdmin",
            table: "OrganizationUser");

        migrationBuilder.DropColumn(
            name: "IsSystemAdmin",
            table: "ApplicationUser");
    }
}
