namespace ChatApi.BusinessLogic.ClassSessions.Models;

/// <summary>A session and whether the given member holds a live (not cancelled) booking for it.</summary>
public sealed record MemberClassSession(ClassSessionSummary Session, bool BookedByMe);
