using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat;

/// <summary>
/// Sends the conversation to the chat model (ADR 0005) with the caller's tools (ADR 0009). It reaches the model only
/// through <see cref="IChatClient"/> and the gym data only through <see cref="IChatToolSet"/>, so the model host is
/// configuration and fakes can replace both in tests. The model is called once per message; tool results go to the
/// client as blocks and sentences, never back to the model.
/// </summary>
public sealed class ChatService(IChatClient chatClient, IChatToolSet toolSet, ILogger<ChatService> logger) : IChatService
{
    // Kept constant, so it is the same on every request (R10).
    private const string SystemPrompt =
        """
        You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers, bookings and
        memberships in a friendly and concise way.
        You can show the member their own bookings with the list_my_bookings tool: use scope "upcoming" for future
        bookings, "past" for earlier or attended classes, and "all" for both.
        You can show the classes on offer with the find_classes tool. Use class_name only when the member names a class.
        Leave out from_day and to_day unless the member names a relative period such as today, tomorrow or next week.
        Days count from today: tomorrow is from_day 1 and to_day 1, next week is from_day 7 and to_day 13. When the member
        names a weekday, leave the days out.
        You cannot book a class or cancel a booking. When asked to, say so plainly and do not pretend that you did it.
        """;

    private const string ModelUnavailableReason =
        "The chat model did not respond. Check that the model host (Ollama by default) is running and the configured model is pulled.";

    private const string ToolFailedReason = "The assistant could not complete the request. Try again later.";

    // The context is bound into the tools and never put into the messages (R11, ADR 0007).
    public async Task<ChatResult> SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history,
        CancellationToken ct = default)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            .. history.Select(turn => new ChatMessage(ToChatRole(turn.Role), turn.Text)),
            new(ChatRole.User, message),
        ];

        var run = toolSet.CreateRun(context);
        var options = new ChatOptions { Tools = [.. run.Tools] };

        ChatResponse response;
        try
        {
            response = await chatClient.GetResponseAsync(messages, options, ct);
        }
        // A tool failed, or the model sent arguments that cannot be bound: the batch stopped and the model was not
        // called again (R9).
        catch (ChatToolException ex)
        {
            logger.LogError(ex, "A chat tool failed.");
            return ChatResult.ToolFailed(ToolFailedReason);
        }
        // The exception types depend on the provider behind IChatClient (HTTP errors, refused connections,
        // timeouts), so every other failure of the model call counts as the model being unavailable.
        // Only a cancellation requested by the caller is rethrown.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The chat model call failed.");
            return ChatResult.ModelUnavailable(ModelUnavailableReason);
        }

        // Each invoked call adds exactly one output or throws, so a call without an output is one of an unknown tool,
        // which ended the loop (TerminateOnUnknownCalls). No partial reply is returned.
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        if (calls.Count != run.Outputs.Count)
        {
            logger.LogError("The chat model made {CallCount} tool calls ({ToolNames}), but {OutputCount} ran.",
                calls.Count, string.Join(", ", calls.Select(c => c.Name)), run.Outputs.Count);
            return ChatResult.ToolFailed(ToolFailedReason);
        }

        // Blocks and sentences come from the tool outputs in call order, and the model's own text beside the calls is
        // dropped (R6). Without a tool call, the reply is the model's text (R8). No feature proposes actions yet.
        var reply = run.Outputs.Count > 0
            ? new ChatReply(
                string.Join("\n", run.Outputs.Select(output => output.Sentence)),
                DateTimeOffset.UtcNow,
                [.. run.Outputs.Select(output => output.Block)],
                ProposedAction: null)
            : new ChatReply(response.Text, DateTimeOffset.UtcNow, Blocks: [], ProposedAction: null);

        return ChatResult.Success(reply);
    }

    private static ChatRole ToChatRole(ChatTurnRole role) => role switch
    {
        ChatTurnRole.User => ChatRole.User,
        ChatTurnRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown chat turn role."),
    };
}
