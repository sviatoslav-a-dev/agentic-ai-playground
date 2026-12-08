using ChatApi.BusinessLogic.ClassSessions.Models;

namespace ChatApi.BusinessLogic.ClassSessions;

public interface IClassSessionService
{
    /// <summary>Returns the sessions that are not cancelled and start in the given window, ordered by start.</summary>
    Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default);

    /// <summary>
    /// Returns the class whose name equals <paramref name="name"/>, ignoring case (ordinal), or null if there is none.
    /// The caller trims the name.
    /// </summary>
    Task<GymClassSummary?> FindClassByNameAsync(string name, CancellationToken ct = default);

    /// <summary>
    /// Returns the sessions that are not cancelled and start in the criteria's window, ordered by start, each with
    /// whether <paramref name="memberId"/> holds a live booking for it. <c>From</c> defaults to now.
    /// </summary>
    Task<IReadOnlyList<MemberClassSession>> FindForMemberAsync(int memberId, ClassSessionSearchCriteria criteria,
        CancellationToken ct = default);
}
