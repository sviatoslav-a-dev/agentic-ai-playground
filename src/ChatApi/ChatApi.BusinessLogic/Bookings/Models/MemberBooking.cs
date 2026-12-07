namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>A member's booking with the details of its class session. Times are UTC.</summary>
public sealed record MemberBooking(
    int BookingId,
    BookingStatus Status,
    DateTimeOffset BookedAt,
    int ClassSessionId,
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName);
