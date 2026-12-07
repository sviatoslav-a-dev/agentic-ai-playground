namespace ChatApi.BusinessLogic.ClassSessions.Models;

/// <summary>A bookable class session. Times are UTC.</summary>
public sealed record ClassSessionSummary(
    int ClassSessionId,
    int GymClassId,
    string ClassName,
    string TrainerName,
    string? Room,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int Capacity,
    int FreePlaces);
