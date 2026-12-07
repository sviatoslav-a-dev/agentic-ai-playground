using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat;

public interface IChatService
{
    /// <summary>
    /// Sends <paramref name="message"/> to the chat model after the earlier turns in <paramref name="history"/>, oldest first,
    /// for the caller in <paramref name="context"/>. The context is never sent to the model.
    /// </summary>
    Task<ChatResult> SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history,
        CancellationToken ct = default);
}
