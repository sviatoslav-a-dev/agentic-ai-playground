namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The model's short text reply, with the data blocks and the proposed action built from service results (ADR 0008).
/// </summary>
public sealed record ChatReply(
    string Text,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ChatBlock> Blocks,
    ChatProposedAction? ProposedAction);
