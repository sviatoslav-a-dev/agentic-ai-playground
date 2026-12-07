using System.Text.Json.Serialization;
using ChatApi.BusinessLogic;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.DataAccess;
using ChatApi.DataAccess.Seeding;
using Mapster;
using MapsterMapper;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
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
    services.ConfigureDataAccess(connectionString, environment.ContentRootPath);

    // The chat model endpoint (ADR 0005). Missing or invalid settings stop the host at startup.
    services.AddOptions<ChatModelOptions>()
        .Bind(configuration.GetSection(ChatModelOptions.SectionName))
        .ValidateDataAnnotations()
        .ValidateOnStart();
    services.ConfigureBusinessLogic();

    // One Mapster config holds the IRegister rules of both layers.
    var config = new TypeAdapterConfig();
    config.Scan(typeof(BusinessLogicServiceCollectionExtensions).Assembly, typeof(Program).Assembly);
    // Compile every registered pair now, so a broken rule fails at startup instead of on the first request.
    config.Compile();
    services.AddSingleton(config);
    services.AddScoped<IMapper, ServiceMapper>();
}
