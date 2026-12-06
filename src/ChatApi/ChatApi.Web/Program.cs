using ChatApi.BusinessLogic;
using ChatApi.DataAccess;
using ChatApi.DataAccess.Seeding;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

ConfigureServices(builder.Services, builder.Configuration, builder.Environment);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    await app.Services.InitializeGymDatabaseAsync();
}

app.MapControllers();

app.Run();

void ConfigureServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
{
    var connectionString = configuration.GetConnectionString("GymDb")
        ?? throw new InvalidOperationException("Connection string 'GymDb' is not configured.");

    // A relative SQLite file path is resolved against the content root, not the current directory.
    services.AddDataAccess(connectionString, environment.ContentRootPath);
    services.AddBusinessLogic();
}
