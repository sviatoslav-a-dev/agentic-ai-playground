using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Repositories;

public interface IClassSessionRepository : IRepository<ClassSession>
{
    /// <summary>The session, tracked, with <c>GymClass</c> and <c>Trainer</c> loaded; null if it does not exist.</summary>
    Task<ClassSession?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default);

    /// <summary>
    /// Sessions that are not cancelled and start at or after <paramref name="from"/> and before <paramref name="to"/>
    /// (no limit when null), optionally of one class. No-tracking, with <c>GymClass</c>, <c>Trainer</c> and only the
    /// live (non-cancelled) <c>Bookings</c> loaded, so <c>Bookings.Count</c> is the number of taken places.
    /// Ordered by start, then by id.
    /// </summary>
    Task<IReadOnlyList<ClassSession>> SearchBookableAsync(DateTime from, DateTime? to, int? gymClassId,
        CancellationToken ct = default);
}
