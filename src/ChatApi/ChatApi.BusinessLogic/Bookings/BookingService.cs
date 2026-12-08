using ChatApi.DataAccess.Entities;
using ChatApi.DataAccess.Repositories;
using ChatApi.DataAccess.Repositories.Models;
using MapsterMapper;
using EntityBookingStatus = ChatApi.DataAccess.Entities.BookingStatus;

using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.BusinessLogic.Bookings;

public sealed class BookingService(
    IBookingRepository bookings,
    IMemberRepository members,
    IMembershipRepository memberships,
    IClassSessionRepository classSessions,
    IMapper mapper) : IBookingService
{
    public async Task<MemberBookingsResult> GetMemberBookingsAsync(int memberId, MemberBookingsFilter filter, CancellationToken ct = default)
    {
        if (!await members.ExistsAsync(memberId, ct))
        {
            return MemberBookingsResult.MemberNotFound(memberId);
        }

        var statuses = mapper.Map<List<EntityBookingStatus>>(filter.Statuses);
        var memberBookings = await bookings.GetForMemberAsync(
            memberId, statuses, filter.StartDate?.UtcDateTime, filter.EndDate?.UtcDateTime, ct);

        return MemberBookingsResult.Success(mapper.Map<List<MemberBooking>>(memberBookings));
    }

    public async Task<BookingCheckResult> CheckBookingAsync(int memberId, int classSessionId, CancellationToken ct = default)
    {
        var (check, _) = await CheckRulesAsync(memberId, classSessionId, DateTime.UtcNow, ct);
        return check;
    }

    public async Task<BookClassResult> BookClassAsync(int memberId, int classSessionId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var (check, session) = await CheckRulesAsync(memberId, classSessionId, now, ct);
        if (!check.Passed || session is null)
        {
            return ToBookClassResult(check);
        }

        var booking = new Booking
        {
            MemberId = memberId,
            ClassSession = session,
            BookedAt = now,
            Status = EntityBookingStatus.Booked,
        };

        var added = await bookings.TryAddAsync(booking, ct);
        if (added.Outcome == AddBookingOutcome.DuplicateLiveBooking)
        {
            return ToBookClassResult(AlreadyBooked(memberId, classSessionId));
        }

        return BookClassResult.Success(mapper.Map<MemberBooking>(booking));
    }

    /// <summary>
    /// Checks the booking rules in the order ADR 0003 lists them, and returns the first that fails, or a pass with the
    /// loaded session (with its details), which <see cref="BookClassAsync"/> books. Both public methods use it, so the
    /// rules live in one place.
    /// </summary>
    private async Task<(BookingCheckResult Check, ClassSession? Session)> CheckRulesAsync(int memberId, int classSessionId,
        DateTime now, CancellationToken ct)
    {
        if (!await members.ExistsAsync(memberId, ct))
        {
            return (BookingCheckResult.Fail(BookingOutcome.NotFound, BookingFailure.MemberNotFound,
                $"Member {memberId} was not found."), null);
        }

        var session = await classSessions.GetByIdWithDetailsAsync(classSessionId, ct);
        if (session is null)
        {
            return (BookingCheckResult.Fail(BookingOutcome.NotFound, BookingFailure.SessionNotFound,
                $"Class session {classSessionId} was not found."), null);
        }

        if (session.IsCancelled)
        {
            return (BookingCheckResult.Fail(BookingOutcome.RuleViolation, BookingFailure.SessionCancelled,
                $"Class session {classSessionId} is cancelled."), null);
        }

        if (session.StartsAt <= now)
        {
            return (BookingCheckResult.Fail(BookingOutcome.RuleViolation, BookingFailure.SessionStarted,
                $"Class session {classSessionId} has already started."), null);
        }

        // The membership range is a DateOnly, compared with the session's UTC date (a known limitation in ADR 0003).
        var sessionDate = DateOnly.FromDateTime(session.StartsAt);
        if (!await memberships.HasActiveAsync(memberId, sessionDate, ct))
        {
            return (BookingCheckResult.Fail(BookingOutcome.RuleViolation, BookingFailure.NoActiveMembership,
                $"Member {memberId} has no active membership on {sessionDate:yyyy-MM-dd}."), null);
        }

        if (await bookings.HasLiveBookingAsync(memberId, classSessionId, ct))
        {
            return (AlreadyBooked(memberId, classSessionId), null);
        }

        if (await bookings.CountLiveAsync(classSessionId, ct) >= session.Capacity)
        {
            return (BookingCheckResult.Fail(BookingOutcome.Conflict, BookingFailure.SessionFull,
                $"Class session {classSessionId} is full."), null);
        }

        return (BookingCheckResult.Pass(), session);
    }

    private static BookingCheckResult AlreadyBooked(int memberId, int classSessionId) =>
        BookingCheckResult.Fail(BookingOutcome.Conflict, BookingFailure.AlreadyBooked,
            $"Member {memberId} already has a booking for class session {classSessionId}.");

    // The outcome and failure pairs are fixed (NotFound, RuleViolation, Conflict), so the REST statuses stay unchanged.
    private static BookClassResult ToBookClassResult(BookingCheckResult check) => check.Outcome switch
    {
        BookingOutcome.NotFound => BookClassResult.NotFound(check.Failure!.Value, check.Reason!),
        BookingOutcome.Conflict => BookClassResult.Conflict(check.Failure!.Value, check.Reason!),
        BookingOutcome.RuleViolation => BookClassResult.RuleViolation(check.Failure!.Value, check.Reason!),
        _ => throw new ArgumentOutOfRangeException(nameof(check), check.Outcome, "A failed check has no failure outcome."),
    };
}
