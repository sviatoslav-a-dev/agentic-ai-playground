using System.Diagnostics.CodeAnalysis;

namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>The result of a booking attempt: the new booking on success, otherwise the outcome and a reason.</summary>
public sealed record BookClassResult(BookingOutcome Outcome, MemberBooking? Booking, string? Reason)
{
    [MemberNotNullWhen(true, nameof(Booking))]
    public bool Succeeded => Outcome == BookingOutcome.Success;

    public static BookClassResult Success(MemberBooking booking) => new(BookingOutcome.Success, booking, null);

    public static BookClassResult NotFound(string reason) => new(BookingOutcome.NotFound, null, reason);

    public static BookClassResult Conflict(string reason) => new(BookingOutcome.Conflict, null, reason);

    public static BookClassResult RuleViolation(string reason) => new(BookingOutcome.RuleViolation, null, reason);
}
