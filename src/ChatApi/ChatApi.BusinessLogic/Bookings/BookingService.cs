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

    public async Task<BookClassResult> BookClassAsync(int memberId, int classSessionId, CancellationToken ct = default)
    {
        // The rules are checked in the order ADR 0003 lists them.
        if (!await members.ExistsAsync(memberId, ct))
        {
            return BookClassResult.NotFound($"Member {memberId} was not found.");
        }

        var session = await classSessions.GetByIdWithDetailsAsync(classSessionId, ct);
        if (session is null)
        {
            return BookClassResult.NotFound($"Class session {classSessionId} was not found.");
        }

        var now = DateTime.UtcNow;
        if (session.IsCancelled)
        {
            return BookClassResult.RuleViolation($"Class session {classSessionId} is cancelled.");
        }

        if (session.StartsAt <= now)
        {
            return BookClassResult.RuleViolation($"Class session {classSessionId} has already started.");
        }

        // The membership range is a DateOnly, compared with the session's UTC date (a known limitation in ADR 0003).
        var sessionDate = DateOnly.FromDateTime(session.StartsAt);
        if (!await memberships.HasActiveAsync(memberId, sessionDate, ct))
        {
            return BookClassResult.RuleViolation($"Member {memberId} has no active membership on {sessionDate:yyyy-MM-dd}.");
        }

        if (await bookings.HasLiveBookingAsync(memberId, classSessionId, ct))
        {
            return AlreadyBooked(memberId, classSessionId);
        }

        if (await bookings.CountLiveAsync(classSessionId, ct) >= session.Capacity)
        {
            return BookClassResult.Conflict($"Class session {classSessionId} is full.");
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
            return AlreadyBooked(memberId, classSessionId);
        }

        return BookClassResult.Success(mapper.Map<MemberBooking>(booking));
    }

    private static BookClassResult AlreadyBooked(int memberId, int classSessionId) =>
        BookClassResult.Conflict($"Member {memberId} already has a booking for class session {classSessionId}.");
}
