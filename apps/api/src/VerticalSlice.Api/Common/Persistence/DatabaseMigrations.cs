using Microsoft.EntityFrameworkCore;

namespace VerticalSlice.Api;

public static class DatabaseMigrations
{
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

            await db.Database.MigrateAsync();
        }
    }
}
