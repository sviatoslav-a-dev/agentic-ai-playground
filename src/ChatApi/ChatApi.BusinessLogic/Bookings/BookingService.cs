using ChatApi.DataAccess;
using ChatApi.DataAccess.Entities;
using MapsterMapper;
using Microsoft.EntityFrameworkCore;
using EntityBookingStatus = ChatApi.DataAccess.Entities.BookingStatus;

using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.BusinessLogic.Bookings;

public sealed class BookingService(GymDbContext dbContext, IMapper mapper) : IBookingService
{
    public async Task<MemberBookingsResult> GetMemberBookingsAsync(int memberId, MemberBookingsFilter filter, CancellationToken ct = default)
    {
        if (!await dbContext.Members.AnyAsync(m => m.Id == memberId, ct))
        {
            return MemberBookingsResult.MemberNotFound(memberId);
        }

        var query = dbContext.Bookings
            .AsNoTracking()
            .Include(b => b.ClassSession).ThenInclude(s => s.GymClass)
            .Include(b => b.ClassSession).ThenInclude(s => s.Trainer)
            .Where(b => b.MemberId == memberId);

        if (filter.Statuses.Count > 0)
        {
            var statuses = mapper.Map<List<EntityBookingStatus>>(filter.Statuses);
            query = query.Where(b => statuses.Contains(b.Status));
        }

        if (filter.StartDate is { } startDate)
        {
            var start = startDate.UtcDateTime;
            query = query.Where(b => b.ClassSession.StartsAt >= start);
        }

        if (filter.EndDate is { } endDate)
        {
            var end = endDate.UtcDateTime;
            query = query.Where(b => b.ClassSession.StartsAt < end);
        }

        var bookings = await query
            .OrderBy(b => b.ClassSession.StartsAt)
            .ThenBy(b => b.Id)
            .ToListAsync(ct);

        return MemberBookingsResult.Success(mapper.Map<List<MemberBooking>>(bookings));
    }

    public async Task<BookClassResult> BookClassAsync(int memberId, int classSessionId, CancellationToken ct = default)
    {
        // The rules are checked in the order ADR 0003 lists them.
        if (!await dbContext.Members.AnyAsync(m => m.Id == memberId, ct))
        {
            return BookClassResult.NotFound($"Member {memberId} was not found.");
        }

        var session = await dbContext.ClassSessions
            .Include(s => s.GymClass)
            .Include(s => s.Trainer)
            .FirstOrDefaultAsync(s => s.Id == classSessionId, ct);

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
        var hasActiveMembership = await dbContext.Memberships.AnyAsync(
            m => m.MemberId == memberId
                && m.Status == MembershipStatus.Active
                && m.StartDate <= sessionDate
                && m.EndDate >= sessionDate,
            ct);

        if (!hasActiveMembership)
        {
            return BookClassResult.RuleViolation($"Member {memberId} has no active membership on {sessionDate:yyyy-MM-dd}.");
        }

        if (await HasLiveBookingAsync(memberId, classSessionId, ct))
        {
            return AlreadyBooked(memberId, classSessionId);
        }

        var liveBookingCount = await dbContext.Bookings.CountAsync(
            b => b.ClassSessionId == classSessionId && b.Status != EntityBookingStatus.Cancelled,
            ct);

        if (liveBookingCount >= session.Capacity)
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
        dbContext.Bookings.Add(booking);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index on (MemberId, ClassSessionId) is the final guard against a concurrent double booking.
            dbContext.ChangeTracker.Clear();
            if (await HasLiveBookingAsync(memberId, classSessionId, ct))
            {
                return AlreadyBooked(memberId, classSessionId);
            }

            throw;
        }

        return BookClassResult.Success(mapper.Map<MemberBooking>(booking));
    }

    private Task<bool> HasLiveBookingAsync(int memberId, int classSessionId, CancellationToken ct) =>
        dbContext.Bookings.AnyAsync(
            b => b.MemberId == memberId && b.ClassSessionId == classSessionId && b.Status != EntityBookingStatus.Cancelled,
            ct);

    private static BookClassResult AlreadyBooked(int memberId, int classSessionId) =>
        BookClassResult.Conflict($"Member {memberId} already has a booking for class session {classSessionId}.");
}
