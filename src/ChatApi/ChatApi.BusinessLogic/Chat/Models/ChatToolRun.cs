using Microsoft.Extensions.AI;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The tools of one chat request, bound to its caller, and the outputs of the calls that ran, in call order (ADR 0009).
/// The calls of a batch run one after another, so the lists need no locking.
/// </summary>
public sealed class ChatToolRun
{
    private readonly List<AITool> tools = [];
    private readonly List<ChatToolOutput> outputs = [];

    public IReadOnlyList<AITool> Tools => tools;

    public IReadOnlyList<ChatToolOutput> Outputs => outputs;

    internal void AddTool(AITool tool) => tools.Add(tool);

    internal void AddOutput(ChatToolOutput output) => outputs.Add(output);
}
