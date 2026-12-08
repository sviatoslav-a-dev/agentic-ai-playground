namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>One item of a <see cref="ChatBlockKind.ClassSessions"/> block. It carries no id (R5, ADR 0008). Times are UTC.</summary>
public sealed record ClassSessionsItem(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    int Capacity,
    int FreePlaces,
    bool IsFull,
    bool BookedByMe);
