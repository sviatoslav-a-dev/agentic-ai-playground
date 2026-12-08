using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.Web.Models;

/// <summary>One item of a <c>MemberBookings</c> chat block. It carries no id (R4, ADR 0008). Times are UTC.</summary>
public sealed record MemberBookingsItemResponse(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    BookingStatus Status);
