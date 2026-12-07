using ChatApi.DataAccess.Entities;
using ChatApi.DataAccess.Repositories.Models;
using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess.Repositories;

public sealed class BookingRepository(GymDbContext dbContext) : BaseRepository<Booking>(dbContext), IBookingRepository
{
    public async Task<IReadOnlyList<Booking>> GetForMemberAsync(int memberId, IReadOnlyCollection<BookingStatus> statuses,
        DateTime? startsFrom, DateTime? startsBefore, CancellationToken ct = default)
    {
        var query = Entities
            .AsNoTracking()
            .Include(b => b.ClassSession).ThenInclude(s => s.GymClass)
            .Include(b => b.ClassSession).ThenInclude(s => s.Trainer)
            .Where(b => b.MemberId == memberId);

        if (statuses.Count > 0)
        {
            query = query.Where(b => statuses.Contains(b.Status));
        }

        if (startsFrom is { } from)
        {
            query = query.Where(b => b.ClassSession.StartsAt >= from);
        }

        if (startsBefore is { } before)
        {
            query = query.Where(b => b.ClassSession.StartsAt < before);
        }

        return await query
            .OrderBy(b => b.ClassSession.StartsAt)
            .ThenBy(b => b.Id)
            .ToListAsync(ct);
    }

    public Task<bool> HasLiveBookingAsync(int memberId, int classSessionId, CancellationToken ct = default) =>
        Entities.AnyAsync(
            b => b.MemberId == memberId && b.ClassSessionId == classSessionId && b.Status != BookingStatus.Cancelled,
            ct);

    public Task<int> CountLiveAsync(int classSessionId, CancellationToken ct = default) =>
        Entities.CountAsync(b => b.ClassSessionId == classSessionId && b.Status != BookingStatus.Cancelled, ct);

    public async Task<AddBookingResult> TryAddAsync(Booking booking, CancellationToken ct = default)
    {
        Entities.Add(booking);

        try
        {
            await DbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index on (MemberId, ClassSessionId) is the final guard against a concurrent double booking.
            DbContext.ChangeTracker.Clear();
            var memberId = booking.MemberId;
            var classSessionId = booking.ClassSession?.Id ?? booking.ClassSessionId;
            if (await HasLiveBookingAsync(memberId, classSessionId, ct))
            {
                return new AddBookingResult(AddBookingOutcome.DuplicateLiveBooking);
            }

            throw;
        }

        return new AddBookingResult(AddBookingOutcome.Added);
    }
}
