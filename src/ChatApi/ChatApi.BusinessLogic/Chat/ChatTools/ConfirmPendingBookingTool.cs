using MapsterMapper;
using Microsoft.Extensions.AI;

using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat.ChatTools;

/// <summary>
/// <c>confirm_pending_booking</c>: reads the proposal back from the last assistant turn of the client-sent history,
/// finds its session again in current data, and books it for the caller under every booking rule (R9–R13,
/// ADR 0011). It has no arguments: the member comes only from the context, and the session only from the proposal.
/// </summary>
public sealed class ConfirmPendingBookingTool(IClassSessionService classSessions, IBookingService bookings, IMapper mapper)
    : IChatTool
{
    private const string NothingToConfirm = "There is nothing to confirm.";

    private static readonly AIFunctionFactoryOptions FactoryOptions = new()
    {
        Name = "confirm_pending_booking",
        Description = "Books the class proposed in your last reply, after the member agreed to it.",
    };

    // The factory schema of a function with only a cancellation token has no properties, so it needs no override.
    public AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run) =>
        AIFunctionFactory.Create((CancellationToken ct) => ConfirmAsync(context, run, ct), FactoryOptions);

    /// <summary>
    /// Works in the order of the spec's Business Rules: the last turn (R9), the proposal (R9, R10), the class (R9), the
    /// session found again (R11) and the booking (R11, R12). Appends exactly one output on every path, with no proposed
    /// action, and returns its sentence.
    /// </summary>
    private async Task<string> ConfirmAsync(ChatRequestContext context, ChatToolRun run, CancellationToken ct)
    {
        // Read once, so the date reading and the start check use the same instant.
        var now = DateTime.UtcNow;
        var today = now.Date;

        try
        {
            // 1. Only the last history item counts, and only an assistant one (R9).
            if (run.History.Count == 0 || run.History[^1] is not { Role: ChatTurnRole.Assistant } last)
            {
                return AddOutput(run, NothingToConfirm);
            }

            // 2. Exactly one proposal line in the exact form, with a date whose weekday matches (R9, R10).
            if (!BookingProposal.TryReadSingle(last.Text, today, out var proposal))
            {
                return AddOutput(run, NothingToConfirm);
            }

            // 3. A class that exists under exactly that name (R9).
            var gymClass = await classSessions.FindClassByNameAsync(proposal.ClassName, ct);
            if (gymClass is null || !string.Equals(gymClass.Name, proposal.ClassName, StringComparison.Ordinal))
            {
                return AddOutput(run, NothingToConfirm);
            }

            // 4. The session found again in current data: same class, start and room, not cancelled, not started (R11).
            var noLongerAvailable =
                $"{proposal.ClassName} on {BookingProposal.FormatDate(proposal.StartsAt)} at {BookingProposal.FormatTime(proposal.StartsAt)} is no longer available. Ask me to find classes again.";
            if (proposal.StartsAt.UtcDateTime <= now)
            {
                return AddOutput(run, noLongerAvailable);
            }

            var criteria = new ClassSessionSearchCriteria(proposal.StartsAt, proposal.StartsAt.AddTicks(1), gymClass.GymClassId);
            var sessions = (await classSessions.FindForMemberAsync(context.MemberId, criteria, ct))
                .Where(s => string.Equals(s.Session.Room, proposal.Room, StringComparison.Ordinal))
                .ToList();
            if (sessions.Count == 0)
            {
                return AddOutput(run, noLongerAvailable);
            }

            if (sessions.Count > 1)
            {
                return AddOutput(run, ProposeBookingTool.MoreThanOneSentence(proposal.ClassName, proposal.StartsAt));
            }

            // 5. The booking, under every rule of POST /members/{memberId}/bookings, for the caller only (R11, R12).
            var session = sessions[0].Session;
            var result = await bookings.BookClassAsync(context.MemberId, session.ClassSessionId, ct);
            if (result.Succeeded)
            {
                var item = mapper.Map<MemberBookingsItem>(result.Booking);
                return AddOutput(run,
                    $"Booked: {session.ClassName}, {BookingProposal.FormatDate(session.StartsAt)} {BookingProposal.FormatTime(session.StartsAt)}.",
                    new ChatBlock<MemberBookingsItem>(ChatBlockKind.MemberBookings, [item]));
            }

            var sentence = result.Failure switch
            {
                // The session changed between the search and the booking (tech design, Risks).
                BookingFailure.SessionNotFound or BookingFailure.SessionCancelled or BookingFailure.SessionStarted => noLongerAvailable,
                { } failure => ProposeBookingTool.RuleFailureSentence(failure, session.ClassName, session.StartsAt),
                null => null,
            };

            // MemberNotFound, or a failure without a rule: unexpected, so the turn fails (R15).
            return AddOutput(run, sentence
                ?? throw new ChatToolException($"confirm_pending_booking could not book: {result.Failure}"));
        }
        catch (Exception ex) when (ex is not ChatToolException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
        {
            throw new ChatToolException("confirm_pending_booking failed.", ex);
        }
    }

    private static string AddOutput(ChatToolRun run, string sentence, ChatBlock? block = null)
    {
        run.AddOutput(new ChatToolOutput(block, sentence));
        return sentence;
    }
}
