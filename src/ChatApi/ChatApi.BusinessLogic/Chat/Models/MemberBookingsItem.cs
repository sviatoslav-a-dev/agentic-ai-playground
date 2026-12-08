using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>One item of a <see cref="ChatBlockKind.MemberBookings"/> block. It carries no id (R4, ADR 0008). Times are UTC.</summary>
public sealed record MemberBookingsItem(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    BookingStatus Status);
