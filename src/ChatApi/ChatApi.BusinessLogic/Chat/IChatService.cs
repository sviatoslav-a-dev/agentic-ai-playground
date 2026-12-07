using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat;

public interface IChatService
{
    /// <summary>Sends <paramref name="message"/> to the chat model after the earlier turns in <paramref name="history"/>, oldest first.</summary>
    Task<ChatResult> SendMessageAsync(string message, IReadOnlyList<ChatTurn> history, CancellationToken ct = default);
}
