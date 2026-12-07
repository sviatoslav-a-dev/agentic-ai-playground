using ChatApi.DataAccess.Entities;
using ChatApi.DataAccess.Repositories.Models;

namespace ChatApi.DataAccess.Repositories;

/// <summary>Bookings. A live booking is one whose status is not <see cref="BookingStatus.Cancelled"/>.</summary>
public interface IBookingRepository : IRepository<Booking>
{
    /// <summary>
    /// A member's bookings, no-tracking, with <c>ClassSession.GymClass</c> and <c>ClassSession.Trainer</c> loaded.
    /// Empty <paramref name="statuses"/> means every status. <paramref name="startsFrom"/> is inclusive and
    /// <paramref name="startsBefore"/> exclusive, both on <c>ClassSession.StartsAt</c> (UTC); a null bound is not limited.
    /// Ordered by session start, then by id.
    /// </summary>
    Task<IReadOnlyList<Booking>> GetForMemberAsync(int memberId, IReadOnlyCollection<BookingStatus> statuses,
        DateTime? startsFrom, DateTime? startsBefore, CancellationToken ct = default);

    /// <summary>Whether the member holds a live booking for the session.</summary>
    Task<bool> HasLiveBookingAsync(int memberId, int classSessionId, CancellationToken ct = default);

    /// <summary>The number of live bookings for the session.</summary>
    Task<int> CountLiveAsync(int classSessionId, CancellationToken ct = default);

    /// <summary>
    /// Adds and saves the booking. If the save fails, the change tracker is cleared and the result is
    /// <see cref="AddBookingOutcome.DuplicateLiveBooking"/> when the member holds a live booking for the session
    /// (the filtered unique index guards against a concurrent double booking); otherwise the exception is rethrown.
    /// </summary>
    Task<AddBookingResult> TryAddAsync(Booking booking, CancellationToken ct = default);
}
