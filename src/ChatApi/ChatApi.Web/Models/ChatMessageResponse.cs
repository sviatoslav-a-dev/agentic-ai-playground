namespace ChatApi.Web.Models;

public sealed record ChatMessageResponse(string Response, DateTimeOffset ReceivedAt);
