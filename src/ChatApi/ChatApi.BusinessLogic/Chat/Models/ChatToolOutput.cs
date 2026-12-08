namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>One tool call's data block and the sentence the server wrote for it (R4, R5).</summary>
public sealed record ChatToolOutput(ChatBlock Block, string Sentence);
