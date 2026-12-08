using ChatApi.BusinessLogic.Chat.ChatTools;
using ChatApi.BusinessLogic.Chat.Models;

namespace ChatApi.BusinessLogic.Chat;

/// <summary>
/// The chat tool set (ADR 0009): builds a request's run from every registered <see cref="IChatTool"/>, each bound to
/// the caller. The tools hold their own logic; the invoker in the chat client registration ends the loop after the
/// last call of the batch.
/// </summary>
public sealed class ChatToolSet(IEnumerable<IChatTool> tools) : IChatToolSet
{
    public ChatToolRun CreateRun(ChatRequestContext context, IReadOnlyList<ChatTurn> history)
    {
        var run = new ChatToolRun(history);
        foreach (var tool in tools)
        {
            run.AddTool(tool.CreateFunction(context, run));
        }

        return run;
    }
}
