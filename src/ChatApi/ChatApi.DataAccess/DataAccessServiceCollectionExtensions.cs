using ChatApi.DataAccess.Seeding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChatApi.DataAccess;

public static class DataAccessServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="GymDbContext"/> (scoped) on SQLite and the <see cref="GymDataSeeder"/>.
    /// A relative SQLite file path in <paramref name="connectionString"/> is resolved against
    /// <paramref name="basePath"/> (the host's content root), not the current directory.
    /// </summary>
    public static IServiceCollection AddDataAccess(this IServiceCollection services, string connectionString, string basePath)
    {
        var connection = new SqliteConnectionStringBuilder(connectionString);
        connection.DataSource = Path.GetFullPath(connection.DataSource, basePath);
        var resolvedConnectionString = connection.ToString();

        services.AddDbContext<GymDbContext>(options => options.UseSqlite(resolvedConnectionString));
        services.AddScoped<GymDataSeeder>();

        return services;
    }
}
