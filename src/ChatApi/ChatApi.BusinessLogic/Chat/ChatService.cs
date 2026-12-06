namespace ChatApi.BusinessLogic.Chat;

/// <summary>Echoes the message for now; the LLM call and gym actions will live here (ADR 0002).</summary>
public sealed class ChatService : IChatService
{
    public Task<ChatReply> SendMessageAsync(string message, CancellationToken ct = default)
    {
        var reply = new ChatReply($"Echo: {message}", DateTimeOffset.UtcNow);

        return Task.FromResult(reply);
    }
}
