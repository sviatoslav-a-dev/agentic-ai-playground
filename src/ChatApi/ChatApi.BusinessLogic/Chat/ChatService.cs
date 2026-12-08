using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat;

/// <summary>
/// Sends the conversation to the chat model (ADR 0005) with the caller's tools (ADR 0009). It reaches the model only
/// through <see cref="IChatClient"/> and the gym data only through <see cref="IChatToolSet"/>, so the model host is
/// configuration and fakes can replace both in tests. The model is called once per message; tool results go to the
/// client as blocks and sentences, never back to the model.
/// </summary>
public sealed class ChatService(IChatClient chatClient, IChatToolSet toolSet, ILogger<ChatService> logger) : IChatService
{
    // Kept constant, so it is the same on every request (R10).
    private const string SystemPrompt =
        """
        You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers, bookings and
        memberships in a friendly and concise way.
        You can show the member their own bookings with the list_my_bookings tool: use scope "upcoming" for future
        bookings, "past" for earlier or attended classes, and "all" for both.
        You can show the classes on offer with the find_classes tool. Use class_name only when the member names a class.
        Leave out from_day and to_day unless the member names a relative period such as today, tomorrow or next week.
        Days count from today: tomorrow is from_day 1 and to_day 1, next week is from_day 7 and to_day 13. When the member
        names a weekday, leave the days out.
        You can book a class for the member after the member confirms a proposal. When the member asks to book a class, call
        propose_booking with the class name, the day (today, tomorrow or a weekday) and, only if the member names one, the
        time as 24-hour HH:mm, for example 18:00 for 6 pm. When the member agrees to the booking proposal in your last reply,
        for example with "yes", call confirm_pending_booking. Never call confirm_pending_booking otherwise. When the member
        changes the proposal, for example "yes, but at 19:00", call propose_booking again.
        You cannot cancel a booking. When asked to, say so plainly and do not pretend that you did it.
        """;

    private const string ModelUnavailableReason =
        "The chat model did not respond. Check that the model host (Ollama by default) is running and the configured model is pulled.";

    private const string ToolFailedReason = "The assistant could not complete the request. Try again later.";

    private const string OneProposalAtATime = "I can book one class at a time. Which one should I book?";

    // The context is bound into the tools and never put into the messages (R11, ADR 0007).
    public async Task<ChatResult> SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history,
        CancellationToken ct = default)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, SystemPrompt),
            .. history.Select(turn => new ChatMessage(ToChatRole(turn.Role), turn.Text)),
            new(ChatRole.User, message),
        ];

        var run = toolSet.CreateRun(context, history);
        var options = new ChatOptions { Tools = [.. run.Tools] };

        ChatResponse response;
        try
        {
            response = await chatClient.GetResponseAsync(messages, options, ct);
        }
        // A tool failed, or the model sent arguments that cannot be bound: the batch stopped and the model was not
        // called again (R9).
        catch (ChatToolException ex)
        {
            logger.LogError(ex, "A chat tool failed.");
            return ChatResult.ToolFailed(ToolFailedReason);
        }
        // The exception types depend on the provider behind IChatClient (HTTP errors, refused connections,
        // timeouts), so every other failure of the model call counts as the model being unavailable.
        // Only a cancellation requested by the caller is rethrown.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The chat model call failed.");
            return ChatResult.ModelUnavailable(ModelUnavailableReason);
        }

        // Each invoked call adds exactly one output or throws, so a call without an output is one of an unknown tool,
        // which ended the loop (TerminateOnUnknownCalls). No partial reply is returned.
        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        if (calls.Count != run.Outputs.Count)
        {
            logger.LogError("The chat model made {CallCount} tool calls ({ToolNames}), but {OutputCount} ran.",
                calls.Count, string.Join(", ", calls.Select(c => c.Name)), run.Outputs.Count);
            return ChatResult.ToolFailed(ToolFailedReason);
        }

        // Blocks, sentences and the proposed action come from the tool outputs in call order, and the model's own text
        // beside the calls is dropped (R14). Without a tool call, the reply is the model's text.
        var reply = run.Outputs.Count > 0
            ? BuildToolReply(run.Outputs)
            : new ChatReply(response.Text, DateTimeOffset.UtcNow, Blocks: [], ProposedAction: null);

        return ChatResult.Success(reply);
    }

    /// <summary>
    /// Builds the reply from the tool outputs in call order: the blocks that are not null, the sentences one per line,
    /// and the proposed action. Only one proposal may stand: with two or more, the first proposal's sentence becomes
    /// the one-at-a-time question, the later proposals' sentences are left out, and there is no action (R8).
    /// </summary>
    private static ChatReply BuildToolReply(IReadOnlyList<ChatToolOutput> outputs)
    {
        var proposals = outputs.Where(output => output.ProposedAction is not null).ToList();
        var merge = proposals.Count > 1;

        var sentences = new List<string>(outputs.Count);
        foreach (var output in outputs)
        {
            if (merge && output.ProposedAction is not null)
            {
                if (ReferenceEquals(output, proposals[0]))
                {
                    sentences.Add(OneProposalAtATime);
                }

                continue;
            }

            sentences.Add(output.Sentence);
        }

        return new ChatReply(
            string.Join("\n", sentences),
            DateTimeOffset.UtcNow,
            [.. outputs.Select(output => output.Block).OfType<ChatBlock>()],
            ProposedAction: proposals.Count == 1 ? proposals[0].ProposedAction : null);
    }

    private static ChatRole ToChatRole(ChatTurnRole role) => role switch
    {
        ChatTurnRole.User => ChatRole.User,
        ChatTurnRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown chat turn role."),
    };
}
