using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VerticalSlice.Api.Common.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261208233616_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApplicationUser",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                NormalizedEmail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IsEmailVerified = table.Column<bool>(type: "bit", nullable: false),
                PhoneNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                ProfileImageUrl = table.Column<string>(type: "nvarchar(max)", nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                IsSystemAdmin = table.Column<bool>(type: "bit", nullable: false),
                ProviderName = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApplicationUser", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Feature",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                Group = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                Description = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                IsKillSwitch = table.Column<bool>(type: "bit", nullable: false),
                IsDeprecated = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Feature", x => x.Id);
            });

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

        migrationBuilder.CreateTable(
            name: "Organization",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Slug = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                WebsiteUrl = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                ContactEmail = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ContactPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                LogoUrl = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Organization", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Permission",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Permission", x => x.Id);
            });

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

        migrationBuilder.CreateTable(
            name: "ApplicationUserOAuthRefreshToken",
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
                Provider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Scope = table.Column<string>(type: "nvarchar(max)", nullable: true),
                TokenHash = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                ReplacedByTokenId = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApplicationUserOAuthRefreshToken", x => x.Id);
                table.ForeignKey(
                    name: "FK_ApplicationUserOAuthRefreshToken_ApplicationUserOAuthRefreshToken_ReplacedByTokenId",
                    column: x => x.ReplacedByTokenId,
                    principalTable: "ApplicationUserOAuthRefreshToken",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_ApplicationUserOAuthRefreshToken_ApplicationUser_UserId",
                    column: x => x.UserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ApplicationUserRefreshToken",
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
                TokenHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                ReplacedByTokenId = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApplicationUserRefreshToken", x => x.Id);
                table.ForeignKey(
                    name: "FK_ApplicationUserRefreshToken_ApplicationUserRefreshToken_ReplacedByTokenId",
                    column: x => x.ReplacedByTokenId,
                    principalTable: "ApplicationUserRefreshToken",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ApplicationUserRefreshToken_ApplicationUser_UserId",
                    column: x => x.UserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "FeatureOverride",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                FeatureId = table.Column<int>(type: "int", nullable: false),
                Scope = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                OrganizationId = table.Column<int>(type: "int", nullable: true),
                UserId = table.Column<int>(type: "int", nullable: true),
                IsEnabled = table.Column<bool>(type: "bit", nullable: true),
                RolloutPercentage = table.Column<int>(type: "int", nullable: true),
                StartsOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                EndsOnUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FeatureOverride", x => x.Id);
                table.ForeignKey(
                    name: "FK_FeatureOverride_ApplicationUser_UserId",
                    column: x => x.UserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_FeatureOverride_Feature_FeatureId",
                    column: x => x.FeatureId,
                    principalTable: "Feature",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_FeatureOverride_Organization_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organization",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "OrganizationAddresses",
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
                Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                IsPrimary = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                Street = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                State = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Country = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                OrganizationId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationAddresses", x => x.Id);
                table.ForeignKey(
                    name: "FK_OrganizationAddresses_Organization_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organization",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "OrganizationUser",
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
                Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                IsAdmin = table.Column<bool>(type: "bit", nullable: false),
                OrganizationEmail = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OrganizationPhone = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OrganizationId = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrganizationUser", x => x.Id);
                table.ForeignKey(
                    name: "FK_OrganizationUser_ApplicationUser_UserId",
                    column: x => x.UserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_OrganizationUser_Organization_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organization",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Role",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                OrganizationId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Role", x => x.Id);
                table.ForeignKey(
                    name: "FK_Role_Organization_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organization",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Todo",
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
                Version = table.Column<long>(type: "bigint", nullable: false),
                OrganizationId = table.Column<int>(type: "int", nullable: false),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                IsCompleted = table.Column<bool>(type: "bit", nullable: false),
                CompletedOn = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Todo", x => x.Id);
                table.ForeignKey(
                    name: "FK_Todo_Organization_OrganizationId",
                    column: x => x.OrganizationId,
                    principalTable: "Organization",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PermissionFeatureSettings",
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
                PermissionId = table.Column<int>(type: "int", nullable: false),
                ExpiresOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                SettingsType = table.Column<string>(type: "nvarchar(34)", maxLength: 34, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PermissionFeatureSettings", x => x.Id);
                table.ForeignKey(
                    name: "FK_PermissionFeatureSettings_Permission_PermissionId",
                    column: x => x.PermissionId,
                    principalTable: "Permission",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RolePermission",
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
                RoleId = table.Column<int>(type: "int", nullable: false),
                PermissionId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RolePermission", x => x.Id);
                table.ForeignKey(
                    name: "FK_RolePermission_Permission_PermissionId",
                    column: x => x.PermissionId,
                    principalTable: "Permission",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_RolePermission_Role_RoleId",
                    column: x => x.RoleId,
                    principalTable: "Role",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserRole",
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
                RoleId = table.Column<int>(type: "int", nullable: false),
                ApplicationUserId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRole", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserRole_ApplicationUser_ApplicationUserId",
                    column: x => x.ApplicationUserId,
                    principalTable: "ApplicationUser",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_UserRole_Role_RoleId",
                    column: x => x.RoleId,
                    principalTable: "Role",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "FeatureConfigurationVersion",
            columns: new[] { "Id", "Token" },
            values: new object[] { 1, new Guid("00000000-0000-0000-0000-000000000000") });

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_CreatedOn",
            table: "ApplicationUser",
            column: "CreatedOn")
            .Annotation("SqlServer:Include", new[] { "FirstName", "LastName", "Email", "IsActive", "IsDeleted" });

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_FirstName",
            table: "ApplicationUser",
            column: "FirstName");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_LastName",
            table: "ApplicationUser",
            column: "LastName");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_NormalizedEmail",
            table: "ApplicationUser",
            column: "NormalizedEmail",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUser_PhoneNumber",
            table: "ApplicationUser",
            column: "PhoneNumber");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserEmailToken_TokenHash",
            table: "ApplicationUserEmailToken",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserEmailToken_UserId_Purpose_UsedAt",
            table: "ApplicationUserEmailToken",
            columns: new[] { "UserId", "Purpose", "UsedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserOAuthRefreshToken_ReplacedByTokenId",
            table: "ApplicationUserOAuthRefreshToken",
            column: "ReplacedByTokenId");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserOAuthRefreshToken_UserId_Provider",
            table: "ApplicationUserOAuthRefreshToken",
            columns: new[] { "UserId", "Provider" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserRefreshToken_ReplacedByTokenId",
            table: "ApplicationUserRefreshToken",
            column: "ReplacedByTokenId",
            unique: true,
            filter: "[ReplacedByTokenId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserRefreshToken_TokenHash",
            table: "ApplicationUserRefreshToken",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApplicationUserRefreshToken_UserId",
            table: "ApplicationUserRefreshToken",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Feature_IsEnabled",
            table: "Feature",
            column: "IsEnabled");

        migrationBuilder.CreateIndex(
            name: "IX_Feature_Name",
            table: "Feature",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_FeatureId_IsEnabled",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "IsEnabled" })
            .Annotation("SqlServer:Include", new[] { "LastUpdatedOn", "LastUpdatedById" });

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_FeatureId_Scope_OrganizationId_UserId",
            table: "FeatureOverride",
            columns: new[] { "FeatureId", "Scope", "OrganizationId", "UserId" },
            unique: true,
            filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_OrganizationId",
            table: "FeatureOverride",
            column: "OrganizationId");

        migrationBuilder.CreateIndex(
            name: "IX_FeatureOverride_UserId",
            table: "FeatureOverride",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_Organization_Slug",
            table: "Organization",
            column: "Slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationAddresses_OrganizationId",
            table: "OrganizationAddresses",
            column: "OrganizationId");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationUser_OrganizationId",
            table: "OrganizationUser",
            column: "OrganizationId");

        migrationBuilder.CreateIndex(
            name: "IX_OrganizationUser_UserId_OrganizationId",
            table: "OrganizationUser",
            columns: new[] { "UserId", "OrganizationId" },
            unique: true)
            .Annotation("SqlServer:Include", new[] { "Status", "IsDeleted", "IsAdmin" });

        migrationBuilder.CreateIndex(
            name: "IX_PermissionFeatureSettings_PermissionId",
            table: "PermissionFeatureSettings",
            column: "PermissionId");

        migrationBuilder.CreateIndex(
            name: "IX_Role_OrganizationId",
            table: "Role",
            column: "OrganizationId");

        migrationBuilder.CreateIndex(
            name: "IX_RolePermission_PermissionId",
            table: "RolePermission",
            column: "PermissionId");

        migrationBuilder.CreateIndex(
            name: "IX_RolePermission_RoleId",
            table: "RolePermission",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "IX_Todo_OrganizationId_CreatedOn",
            table: "Todo",
            columns: new[] { "OrganizationId", "CreatedOn" });

        migrationBuilder.CreateIndex(
            name: "IX_UserRole_ApplicationUserId",
            table: "UserRole",
            column: "ApplicationUserId");

        migrationBuilder.CreateIndex(
            name: "IX_UserRole_RoleId",
            table: "UserRole",
            column: "RoleId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApplicationUserEmailToken");

        migrationBuilder.DropTable(
            name: "ApplicationUserOAuthRefreshToken");

        migrationBuilder.DropTable(
            name: "ApplicationUserRefreshToken");

        migrationBuilder.DropTable(
            name: "FeatureConfigurationVersion");

        migrationBuilder.DropTable(
            name: "FeatureOverride");

        migrationBuilder.DropTable(
            name: "OrganizationAddresses");

        migrationBuilder.DropTable(
            name: "OrganizationUser");

        migrationBuilder.DropTable(
            name: "PermissionFeatureSettings");

        migrationBuilder.DropTable(
            name: "RolePermission");

        migrationBuilder.DropTable(
            name: "Todo");

        migrationBuilder.DropTable(
            name: "UserRole");

        migrationBuilder.DropTable(
            name: "Feature");

        migrationBuilder.DropTable(
            name: "Permission");

        migrationBuilder.DropTable(
            name: "ApplicationUser");

        migrationBuilder.DropTable(
            name: "Role");

        migrationBuilder.DropTable(
            name: "Organization");
    }
}
