using ChatApi.DataAccess;
using ChatApi.DataAccess.Entities;
using MapsterMapper;
using Microsoft.EntityFrameworkCore;

using ChatApi.BusinessLogic.ClassSessions.Models;

namespace ChatApi.BusinessLogic.ClassSessions;

public sealed class ClassSessionService(GymDbContext dbContext, IMapper mapper) : IClassSessionService
{
    public async Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default)
    {
        var from = criteria.From?.UtcDateTime ?? DateTime.UtcNow;

        var query = dbContext.ClassSessions
            .AsNoTracking()
            .Include(s => s.GymClass)
            .Include(s => s.Trainer)
            // Only live bookings are loaded, so Bookings.Count is the number of taken places.
            .Include(s => s.Bookings.Where(b => b.Status != BookingStatus.Cancelled))
            .Where(s => !s.IsCancelled && s.StartsAt >= from);

        if (criteria.To is { } toValue)
        {
            var to = toValue.UtcDateTime;
            query = query.Where(s => s.StartsAt < to);
        }

        if (criteria.GymClassId is { } gymClassId)
        {
            query = query.Where(s => s.GymClassId == gymClassId);
        }

        var sessions = await query
            .OrderBy(s => s.StartsAt)
            .ThenBy(s => s.Id)
            .ToListAsync(ct);

        return mapper.Map<List<ClassSessionSummary>>(sessions);
    }
}
