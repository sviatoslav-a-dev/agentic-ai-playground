namespace ChatApi.BusinessLogic.ClassSessions.Models;

/// <param name="From">Inclusive lower bound on the session start. Defaults to now.</param>
/// <param name="To">Exclusive upper bound on the session start. No limit when null.</param>
/// <param name="GymClassId">Limits the search to one class type when set.</param>
public sealed record ClassSessionSearchCriteria(DateTimeOffset? From, DateTimeOffset? To, int? GymClassId);
