namespace ChatApi.Web.Models;

/// <summary>One item of a <c>ClassSessions</c> chat block. It carries no id (R5, ADR 0008). Times are UTC.</summary>
public sealed record ClassSessionsItemResponse(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    int Capacity,
    int FreePlaces,
    bool IsFull,
    bool BookedByMe);
