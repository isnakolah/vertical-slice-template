using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261208033038_NormalizedEmail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ApplicationUser_Email",
            table: "ApplicationUser");

        migrationBuilder.AddColumn<string>(
            name: "NormalizedEmail",
            table: "ApplicationUser",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "");

        // Existing rows, before the unique index: every one is '' until now. LOWER is SQL Server's invariant-enough
        // lowercase for email addresses; ApplicationUser.NormalizeEmail does the same for every row written after this.
        // Two accounts whose emails differ only in case or surrounding spaces make the index fail here: merge or rename
        // one, then run the migration again.
        migrationBuilder.Sql("UPDATE [ApplicationUser] SET [NormalizedEmail] = LOWER(LTRIM(RTRIM([Email])));");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_NormalizedEmail",
            table: "ApplicationUser",
            column: "NormalizedEmail",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ApplicationUser_NormalizedEmail",
            table: "ApplicationUser");

        migrationBuilder.DropColumn(
            name: "NormalizedEmail",
            table: "ApplicationUser");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_Email",
            table: "ApplicationUser",
            column: "Email",
            unique: true);
    }
}
