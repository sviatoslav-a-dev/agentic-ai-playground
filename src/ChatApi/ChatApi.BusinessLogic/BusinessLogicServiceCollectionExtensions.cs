using ChatApi.BusinessLogic.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace ChatApi.BusinessLogic;

public static class BusinessLogicServiceCollectionExtensions
{
    /// <summary>
    /// Registers the business-logic services. They are scoped so they can depend on the scoped GymDbContext.
    /// </summary>
    public static IServiceCollection AddBusinessLogic(this IServiceCollection services)
    {
        services.AddScoped<IChatService, ChatService>();

        return services;
    }
}
