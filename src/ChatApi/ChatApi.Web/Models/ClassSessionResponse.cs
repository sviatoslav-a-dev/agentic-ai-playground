namespace ChatApi.Web.Models;

public sealed record ClassSessionResponse(
    int ClassSessionId,
    int GymClassId,
    string ClassName,
    string TrainerName,
    string? Room,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int Capacity,
    int FreePlaces);
