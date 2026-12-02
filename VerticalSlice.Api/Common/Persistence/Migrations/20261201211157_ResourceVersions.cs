using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResourceVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "FeatureOverride");

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Todo",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Role",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Permission",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Organization",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "FeatureOverride",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Feature",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "ApplicationUser",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Todo");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Role");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Permission");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "FeatureOverride");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Feature");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "ApplicationUser");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "FeatureOverride",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }
    }
}
