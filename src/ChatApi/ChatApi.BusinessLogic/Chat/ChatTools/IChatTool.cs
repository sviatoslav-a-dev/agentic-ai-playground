using Microsoft.Extensions.AI;

using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat.ChatTools;

/// <summary>
/// One chat tool (ADR 0009). Scoped, so it uses the request's services. <see cref="IChatToolSet"/> asks every tool
/// for its function when it builds a request's run.
/// </summary>
public interface IChatTool
{
    /// <summary>
    /// Creates the function the model sees, bound to the caller in <paramref name="context"/>. Each call of the
    /// function appends one output to <paramref name="run"/>. The schema and the arguments never contain the member id
    /// (R11), and the function never sets <c>Terminate</c>. An unexpected failure is thrown as a
    /// <see cref="Exceptions.ChatToolException"/>.
    /// </summary>
    AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run);
}
