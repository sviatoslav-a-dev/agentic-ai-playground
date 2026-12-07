using ChatApi.BusinessLogic.ClassSessions.Models;

namespace ChatApi.BusinessLogic.ClassSessions;

public interface IClassSessionService
{
    /// <summary>Returns the sessions that are not cancelled and start in the given window, ordered by start.</summary>
    Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default);
}
