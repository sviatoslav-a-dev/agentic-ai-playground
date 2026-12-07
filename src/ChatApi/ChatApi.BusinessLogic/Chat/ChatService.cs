using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat;

/// <summary>
/// Sends the conversation to the chat model (ADR 0005). Depends only on <see cref="IChatClient"/>, so the model host
/// is configuration and a fake client can replace it in tests.
/// </summary>
public sealed class ChatService(IChatClient chatClient, ILogger<ChatService> logger) : IChatService
{
    private const string SystemPrompt =
        """
        You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers,
        bookings and memberships in a friendly and concise way.
        You cannot look up gym data or perform actions such as booking or cancelling a class yet.
        When asked to, say so plainly and do not pretend that you did it.
        """;

    private const string ModelUnavailableReason =
        "The chat model did not respond. Check that the model host (Ollama by default) is running and the configured model is pulled.";

    // The context identifies the caller for later tools; it is never put into the messages (R4, ADR 0007).
    public async Task<ChatResult> SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history,
        CancellationToken ct = default)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            .. history.Select(turn => new ChatMessage(ToChatRole(turn.Role), turn.Text)),
            new(ChatRole.User, message),
        ];

        ChatResponse response;
        try
        {
            response = await chatClient.GetResponseAsync(messages, cancellationToken: ct);
        }
        // The exception types depend on the provider behind IChatClient (HTTP errors, refused connections,
        // timeouts), so every failure of the model call counts as the model being unavailable.
        // Only a cancellation requested by the caller is rethrown.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The chat model call failed.");
            return ChatResult.ModelUnavailable(ModelUnavailableReason);
        }

        // No feature fills blocks or proposes actions yet (ADR 0008).
        return ChatResult.Success(new ChatReply(response.Text, DateTimeOffset.UtcNow, Blocks: [], ProposedAction: null));
    }

    private static ChatRole ToChatRole(ChatTurnRole role) => role switch
    {
        ChatTurnRole.User => ChatRole.User,
        ChatTurnRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown chat turn role."),
    };
}
