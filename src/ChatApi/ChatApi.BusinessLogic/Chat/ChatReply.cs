namespace ChatApi.BusinessLogic.Chat;

public sealed record ChatReply(string Text, DateTimeOffset ReceivedAt);
