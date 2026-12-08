using System.ClientModel;
using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.ChatTools;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.Exceptions;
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
        services.AddScoped<IChatToolSet, ChatToolSet>();
        // Every chat tool is offered to the model on every request; add new tools here (ADR 0009).
        services.AddScoped<IChatTool, ListMyBookingsTool>();
        services.AddScoped<IChatTool, FindClassesTool>();
        services.AddScoped<IChatTool, ProposeBookingTool>();
        services.AddScoped<IChatTool, ConfirmPendingBookingTool>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IClassSessionService, ClassSessionService>();
        services.AddScoped<IMemberService, MemberService>();

        return services;
    }

    /// <summary>
    /// Registers one singleton <see cref="IChatClient"/> for any OpenAI-compatible endpoint (ADR 0005).
    /// Provider types stay in this method; middleware such as function invocation is added to the builder here.
    /// The client is built once, so a change of <see cref="ChatModelOptions"/> needs a restart.
    /// The pipeline, outermost first (ADR 0009):
    /// <list type="number">
    /// <item>Function invocation that runs every call of the model's batch, one after another, then stops, so each
    /// message makes exactly one model call. The first tool exception is rethrown, never sent to the model.</item>
    /// <item>Reasoning off unless the caller set reasoning, so every call skips the model's thinking.</item>
    /// <item>Logging of each real model request, with its tool schema at <c>Trace</c> level.</item>
    /// </list>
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
            .UseFunctionInvocation(configure: functionInvocation =>
            {
                functionInvocation.FunctionInvoker = InvokeChatToolAsync;
                // The calls share the request's scoped DbContext, which is not thread-safe.
                functionInvocation.AllowConcurrentInvocation = false;
                // The first tool exception is rethrown to ChatService instead of being sent to the model (R9).
                functionInvocation.MaximumConsecutiveErrorsPerRequest = 0;
                // A call of an unknown tool ends the loop without a second model call; ChatService reports it (R7, R9).
                functionInvocation.TerminateOnUnknownCalls = true;
            })
            .ConfigureOptions(options => options.Reasoning ??= new ReasoningOptions { Effort = ReasoningEffort.None })
            .UseLogging();
    }

    /// <summary>
    /// Invokes one chat tool and ends the loop after the last call of the model's batch, so every call of the batch
    /// runs and the model is not called again (R6, R7). A tool must never set <c>Terminate</c> itself: that would
    /// drop the later calls of the same batch (ADR 0009).
    /// Any failure, including arguments the model sent that cannot be bound, becomes a <see cref="ChatToolException"/>,
    /// so ChatService can tell it apart from an unavailable model (R9). A cancellation by the caller is rethrown.
    /// </summary>
    private static async ValueTask<object?> InvokeChatToolAsync(FunctionInvocationContext context, CancellationToken ct)
    {
        object? result;
        try
        {
            result = await context.Function.InvokeAsync(context.Arguments, ct);
        }
        catch (Exception ex) when (ex is not ChatToolException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
        {
            throw new ChatToolException($"The chat tool {context.Function.Name} failed.", ex);
        }

        if (context.FunctionCallIndex == context.FunctionCount - 1)
        {
            context.Terminate = true;
        }

        return result;
    }
}
