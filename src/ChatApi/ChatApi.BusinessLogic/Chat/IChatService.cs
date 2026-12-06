namespace ChatApi.BusinessLogic.Chat;

public interface IChatService
{
    Task<ChatReply> SendMessageAsync(string message, CancellationToken ct = default);
}
