using ChatApi.BusinessLogic.Bookings;

namespace ChatApi.Web.Models;

public sealed record MemberBookingResponse(
    int BookingId,
    BookingStatus Status,
    DateTimeOffset BookedAt,
    int ClassSessionId,
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName);
