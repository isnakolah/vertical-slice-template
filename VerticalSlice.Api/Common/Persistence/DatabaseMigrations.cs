using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace VerticalSlice.Api;

public static class DatabaseMigrations
{
    private const string BaselineMigrationId = "20261116133757_Baseline";

    extension(ApplicationDbContext db)
    {
        public async Task MigrateDatabaseAsync()
        {
            // The in-memory provider, used for local development and tests, has no migrations.
            if (!db.Database.IsRelational())
            {
                await db.Database.EnsureCreatedAsync();
                return;
            }

            await MarkBaselineAppliedOnExistingDatabaseAsync(db);
            await db.Database.MigrateAsync();
        }
    }

    /// <summary>
    /// Databases from before migrations were made by EnsureCreated, so they already have the baseline
    /// schema but no history. Without this, the baseline migration would fail on its first CREATE TABLE.
    /// </summary>
    private static async Task MarkBaselineAppliedOnExistingDatabaseAsync(ApplicationDbContext db)
    {
        IRelationalDatabaseCreator creator = db.GetService<IRelationalDatabaseCreator>();
        IHistoryRepository history = db.GetService<IHistoryRepository>();

        if (!await creator.ExistsAsync() || await history.ExistsAsync() || !await creator.HasTablesAsync())
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(history.GetCreateScript());
        await db.Database.ExecuteSqlRawAsync(
            history.GetInsertScript(new HistoryRow(BaselineMigrationId, ProductInfo.GetVersion())));
    }
}
