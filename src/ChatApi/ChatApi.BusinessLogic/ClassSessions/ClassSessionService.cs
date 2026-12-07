using ChatApi.DataAccess.Repositories;
using MapsterMapper;

using ChatApi.BusinessLogic.ClassSessions.Models;

namespace ChatApi.BusinessLogic.ClassSessions;

public sealed class ClassSessionService(IClassSessionRepository classSessions, IMapper mapper) : IClassSessionService
{
    public async Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default)
    {
        var from = criteria.From?.UtcDateTime ?? DateTime.UtcNow;
        var to = criteria.To?.UtcDateTime;

        var sessions = await classSessions.SearchBookableAsync(from, to, criteria.GymClassId, ct);

        return mapper.Map<List<ClassSessionSummary>>(sessions);
    }
}
