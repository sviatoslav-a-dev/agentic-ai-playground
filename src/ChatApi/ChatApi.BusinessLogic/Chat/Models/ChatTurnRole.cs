namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>Who wrote an earlier turn. There is no System role: the system prompt is fixed by <see cref="ChatService"/>.</summary>
public enum ChatTurnRole
{
    User,
    Assistant,
}
