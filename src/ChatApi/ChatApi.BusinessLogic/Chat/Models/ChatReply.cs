namespace ChatApi.BusinessLogic.Chat.Models;

public sealed record ChatReply(string Text, DateTimeOffset ReceivedAt);
