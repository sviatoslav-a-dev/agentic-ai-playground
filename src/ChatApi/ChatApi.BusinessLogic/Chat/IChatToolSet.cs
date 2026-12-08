using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat;

/// <summary>
/// Creates the chat tools for one request, bound to its caller (R1, R11, ADR 0009). Scoped, so the tools use the
/// request's services. The caller is captured by the tools and never appears in a tool schema or argument.
/// </summary>
public interface IChatToolSet
{
    /// <summary>
    /// Creates the tools for the caller in <paramref name="context"/>, with no outputs yet. The run carries the
    /// request's <paramref name="history"/>, which a tool may read (R9); it is client data, not part of the caller.
    /// </summary>
    ChatToolRun CreateRun(ChatRequestContext context, IReadOnlyList<ChatTurn> history);
}
