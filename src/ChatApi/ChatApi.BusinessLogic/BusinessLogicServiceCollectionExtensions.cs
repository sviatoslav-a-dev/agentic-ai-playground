using System.ClientModel;
using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.BusinessLogic.Members;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenAI;

namespace ChatApi.BusinessLogic;

public static class BusinessLogicServiceCollectionExtensions
{
    /// <summary>
    /// Configures the business-logic layer: its services and the chat model client. The services are scoped so they
    /// can depend on the scoped DataAccess repositories. The caller must bind and validate <see cref="ChatModelOptions"/>.
    /// </summary>
    public static IServiceCollection ConfigureBusinessLogic(this IServiceCollection services)
    {
        AddChatModel(services);

        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IClassSessionService, ClassSessionService>();
        services.AddScoped<IMemberService, MemberService>();

        return services;
    }

    /// <summary>
    /// Registers one singleton <see cref="IChatClient"/> for any OpenAI-compatible endpoint (ADR 0005).
    /// Provider types stay in this method; middleware such as function invocation is added to the builder here.
    /// The client is built once, so a change of <see cref="ChatModelOptions"/> needs a restart.
    /// </summary>
    private static void AddChatModel(IServiceCollection services)
    {
        services.AddChatClient(serviceProvider =>
            {
                var chatModel = serviceProvider.GetRequiredService<IOptions<ChatModelOptions>>().Value;

                // Ollama ignores the key, but the OpenAI client requires one.
                var apiKey = string.IsNullOrWhiteSpace(chatModel.ApiKey) ? "ollama" : chatModel.ApiKey;
                var clientOptions = new OpenAIClientOptions
                {
                    Endpoint = chatModel.Endpoint,
                    NetworkTimeout = TimeSpan.FromSeconds(chatModel.TimeoutSeconds),
                };

                return new OpenAIClient(new ApiKeyCredential(apiKey), clientOptions)
                    .GetChatClient(chatModel.Model)
                    .AsIChatClient();
            })
            .UseLogging();
    }
}
