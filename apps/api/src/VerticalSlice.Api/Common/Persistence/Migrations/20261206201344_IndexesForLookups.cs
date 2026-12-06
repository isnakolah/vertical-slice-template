using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261206201344_IndexesForLookups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OrganizationUser_UserId",
            table: "OrganizationUser");

        migrationBuilder.AlterColumn<string>(
            name: "Status",
            table: "OrganizationUser",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(max)");

        migrationBuilder.AlterColumn<string>(
            name: "Status",
            table: "Organization",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(max)");

        migrationBuilder.AlterColumn<string>(
            name: "Scope",
            table: "FeatureOverride",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(450)");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationUser_UserId_OrganizationId",
            table: "OrganizationUser",
            columns: new[] { "UserId", "OrganizationId" },
            unique: true)
            .Annotation("SqlServer:Include", new[] { "Status", "IsDeleted", "IsAdmin" });

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_Lookup",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "Scope", "OrganizationId", "UserId" })
            .Annotation("SqlServer:Include", new[] { "IsEnabled", "StartsOnUtc", "EndsOnUtc", "IsDeleted" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_OrganizationUser_UserId_OrganizationId",
            table: "OrganizationUser");

        migrationBuilder.DropIndex(
            name: "IX_FeatureOverride_Lookup",
            table: "FeatureOverride");

        migrationBuilder.AlterColumn<string>(
            name: "Status",
            table: "OrganizationUser",
            type: "nvarchar(max)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(32)",
            oldMaxLength: 32);

        migrationBuilder.AlterColumn<string>(
            name: "Status",
            table: "Organization",
            type: "nvarchar(max)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(32)",
            oldMaxLength: 32);

        migrationBuilder.AlterColumn<string>(
            name: "Scope",
            table: "FeatureOverride",
            type: "nvarchar(450)",
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(32)",
            oldMaxLength: 32);

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationUser_UserId",
            table: "OrganizationUser",
            column: "UserId");
    }
}
