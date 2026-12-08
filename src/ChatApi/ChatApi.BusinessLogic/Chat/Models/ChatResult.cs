using System.Diagnostics.CodeAnalysis;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>The result of a chat message: the model's reply on success, otherwise the outcome and a reason.</summary>
public sealed record ChatResult(ChatOutcome Outcome, ChatReply? Reply, string? Reason)
{
    [MemberNotNullWhen(true, nameof(Reply))]
    public bool Succeeded => Outcome == ChatOutcome.Success;

    public static ChatResult Success(ChatReply reply) => new(ChatOutcome.Success, reply, null);

    public static ChatResult ModelUnavailable(string reason) => new(ChatOutcome.ModelUnavailable, null, reason);

    public static ChatResult ToolFailed(string reason) => new(ChatOutcome.ToolFailed, null, reason);
}
