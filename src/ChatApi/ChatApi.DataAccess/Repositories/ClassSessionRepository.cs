using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess.Repositories;

public sealed class ClassSessionRepository(GymDbContext dbContext) : BaseRepository<ClassSession>(dbContext), IClassSessionRepository
{
    public Task<ClassSession?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default) =>
        Entities
            .Include(s => s.GymClass)
            .Include(s => s.Trainer)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<ClassSession>> SearchBookableAsync(DateTime from, DateTime? to, int? gymClassId,
        CancellationToken ct = default)
    {
        var query = Entities
            .AsNoTracking()
            .Include(s => s.GymClass)
            .Include(s => s.Trainer)
            // Only live bookings are loaded, so Bookings.Count is the number of taken places.
            .Include(s => s.Bookings.Where(b => b.Status != BookingStatus.Cancelled))
            .Where(s => !s.IsCancelled && s.StartsAt >= from);

        if (to is { } toValue)
        {
            query = query.Where(s => s.StartsAt < toValue);
        }

        if (gymClassId is { } classId)
        {
            query = query.Where(s => s.GymClassId == classId);
        }

        return await query
            .OrderBy(s => s.StartsAt)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);
    }
}
