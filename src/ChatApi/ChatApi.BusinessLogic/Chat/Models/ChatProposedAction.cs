namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>An action the server proposes to the member (ADR 0008). For display only: it carries no id or token.</summary>
public sealed record ChatProposedAction(string Kind, string Summary);
