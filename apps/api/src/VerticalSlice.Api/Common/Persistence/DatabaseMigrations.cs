using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

/// <summary>Brings the database up to date at startup.</summary>
public static class DatabaseMigrations
{
    extension(ApplicationDbContext db)
    {
        /// <summary>Applies any pending migrations, creating the database if it doesn't exist.</summary>
        public async Task MigrateDatabaseAsync()
        {
            // The in-memory provider, used for local development and tests, has no migrations.
            if (!db.Database.IsRelational())
            {
                await db.Database.EnsureCreatedAsync();
                return;
            }

            await db.Database.MigrateAsync();
        }
    }
}
