using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;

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
