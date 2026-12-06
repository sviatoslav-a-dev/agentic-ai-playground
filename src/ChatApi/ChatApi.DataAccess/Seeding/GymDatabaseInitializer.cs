using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChatApi.DataAccess.Seeding;

public static class GymDatabaseInitializer
{
    /// <summary>
    /// Creates the SQLite file if needed, applies pending migrations and seeds an empty database.
    /// A development convenience only (see ADR 0001): call it in the Development environment.
    /// </summary>
    public static async Task InitializeGymDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<GymDbContext>();
        var seeder = scope.ServiceProvider.GetRequiredService<GymDataSeeder>();

        // SQLite creates the file but not its folder.
        var directory = Path.GetDirectoryName(db.Database.GetDbConnection().DataSource);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await db.Database.MigrateAsync(ct);
        await seeder.SeedAsync(DateTime.UtcNow, ct);
    }
}
