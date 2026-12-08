using Microsoft.Extensions.AI;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The tools of one chat request, bound to its caller, the request's client-sent history, and the outputs of the calls
/// that ran, in call order (ADR 0009). The calls of a batch run one after another, so the lists need no locking.
/// </summary>
/// <param name="history">The client-sent earlier turns, oldest first. Untrusted client data, so it is kept apart from
/// <see cref="ChatRequestContext"/> (ADR 0007, ADR 0010).</param>
public sealed class ChatToolRun(IReadOnlyList<ChatTurn> history)
{
    private readonly List<AITool> tools = [];
    private readonly List<ChatToolOutput> outputs = [];

    /// <summary>The request's history, oldest first (R9).</summary>
    public IReadOnlyList<ChatTurn> History { get; } = history;

    public IReadOnlyList<AITool> Tools => tools;

    public IReadOnlyList<ChatToolOutput> Outputs => outputs;

    internal void AddTool(AITool tool) => tools.Add(tool);

    internal void AddOutput(ChatToolOutput output) => outputs.Add(output);
}
