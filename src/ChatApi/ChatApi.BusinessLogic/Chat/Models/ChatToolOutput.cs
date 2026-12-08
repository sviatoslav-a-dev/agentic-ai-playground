namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// One tool call's output: its data block, if any, the sentence the server wrote for it, and the action it proposes,
/// if any (ADR 0008). <see cref="ChatService"/> builds the reply from the outputs in call order.
/// </summary>
public sealed record ChatToolOutput(ChatBlock? Block, string Sentence, ChatProposedAction? ProposedAction = null);
