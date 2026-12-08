using ChatApi.DataAccess.Repositories;
using MapsterMapper;

using ChatApi.BusinessLogic.ClassSessions.Models;

namespace ChatApi.BusinessLogic.ClassSessions;

public sealed class ClassSessionService(IClassSessionRepository classSessions, IGymClassRepository gymClasses, IMapper mapper)
    : IClassSessionService
{
    public async Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default)
    {
        var from = criteria.From?.UtcDateTime ?? DateTime.UtcNow;
        var to = criteria.To?.UtcDateTime;

        var sessions = await classSessions.SearchBookableAsync(from, to, criteria.GymClassId, ct);

        return mapper.Map<List<ClassSessionSummary>>(sessions);
    }

    public async Task<GymClassSummary?> FindClassByNameAsync(string name, CancellationToken ct = default)
    {
        // Matched in memory: SQLite's NOCASE folds only ASCII letters, and there are few classes.
        var classes = await gymClasses.GetAllAsync(ct);
        var match = classes.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        return match is null ? null : new GymClassSummary(match.Id, match.Name);
    }

    public async Task<IReadOnlyList<MemberClassSession>> FindForMemberAsync(int memberId, ClassSessionSearchCriteria criteria,
        CancellationToken ct = default)
    {
        var from = criteria.From?.UtcDateTime ?? DateTime.UtcNow;
        var to = criteria.To?.UtcDateTime;

        // The loaded bookings are the live ones only, so they serve both FreePlaces and BookedByMe.
        var sessions = await classSessions.SearchBookableAsync(from, to, criteria.GymClassId, ct);

        return
        [
            .. sessions.Select(session => new MemberClassSession(
                mapper.Map<ClassSessionSummary>(session),
                session.Bookings.Any(b => b.MemberId == memberId))),
        ];
    }
}
