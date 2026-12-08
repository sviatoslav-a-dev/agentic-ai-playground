namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// The kinds of chat data blocks (ADR 0008). Serialized as strings, so the JSON contract is the kind's name.
/// Each chat feature that returns data adds its kind here.
/// </summary>
public enum ChatBlockKind
{
    /// <summary>The caller's bookings; the items are <see cref="MemberBookingsItem"/>s (R4).</summary>
    MemberBookings,

    /// <summary>Class sessions found by <c>find_classes</c>; the items are <see cref="ClassSessionsItem"/>s (R5).</summary>
    ClassSessions,
}
