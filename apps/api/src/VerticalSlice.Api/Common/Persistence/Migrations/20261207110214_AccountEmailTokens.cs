using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261207110214_AccountEmailTokens : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApplicationUserEmailToken",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CreatedById = table.Column<int>(type: "int", nullable: true),
                CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                LastUpdatedById = table.Column<int>(type: "int", nullable: true),
                LastUpdatedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                DeletedById = table.Column<int>(type: "int", nullable: true),
                DeletedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                UserId = table.Column<int>(type: "int", nullable: false),
                Purpose = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                TokenHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UsedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApplicationUserEmailToken", x => x.Id);
                table.ForeignKey(
                    name: "FK_ApplicationUserEmailToken_ApplicationUser_UserId",
                    column: x => x.UserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserEmailToken_TokenHash",
            table: "ApplicationUserEmailToken",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserEmailToken_UserId_Purpose_UsedAt",
            table: "ApplicationUserEmailToken",
            columns: new[] { "UserId", "Purpose", "UsedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApplicationUserEmailToken");
    }
}
