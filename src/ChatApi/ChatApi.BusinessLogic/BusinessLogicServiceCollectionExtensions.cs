using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.ClassSessions;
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
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IClassSessionService, ClassSessionService>();

        return services;
    }
}
