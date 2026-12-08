namespace ChatApi.BusinessLogic.ClassSessions.Models;

/// <summary>A class the gym offers, with its name as stored (for example "Yoga").</summary>
public sealed record GymClassSummary(int GymClassId, string Name);
