namespace ChatApi.Models;

public sealed record ChatMessageResponse(string Response, DateTimeOffset ReceivedAt);
