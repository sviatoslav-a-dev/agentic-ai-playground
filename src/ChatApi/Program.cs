using ChatApi.Data;
using ChatApi.Data.Seeding;
using ChatApi.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

ConfigureServices(builder.Services);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    await app.InitializeGymDatabaseAsync();
}

app.MapControllers();

app.Run();

void ConfigureServices(IServiceCollection services)
{
    services.AddDbContext<GymDbContext>((sp, options) =>
    {
        var environment = sp.GetRequiredService<IHostEnvironment>();
        var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("GymDb")
            ?? throw new InvalidOperationException("Connection string 'GymDb' is not configured.");

        // Resolve a relative file path against the content root, not the current directory.
        var connection = new SqliteConnectionStringBuilder(connectionString);
        connection.DataSource = Path.GetFullPath(connection.DataSource, environment.ContentRootPath);
        options.UseSqlite(connection.ToString());
    });
    services.AddScoped<GymDataSeeder>();
}
