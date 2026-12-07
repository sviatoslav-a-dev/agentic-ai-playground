namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>An earlier turn of the conversation, sent back by the client with every message (ADR 0005).</summary>
public sealed record ChatTurn(ChatTurnRole Role, string Text);
