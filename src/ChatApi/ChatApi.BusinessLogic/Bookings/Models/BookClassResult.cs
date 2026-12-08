using System.Diagnostics.CodeAnalysis;

namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>
/// The result of a booking attempt: the new booking on success, otherwise the outcome, a reason and the rule that
/// failed. <see cref="Failure"/> is null on success.
/// </summary>
public sealed record BookClassResult(BookingOutcome Outcome, MemberBooking? Booking, string? Reason, BookingFailure? Failure)
{
    [MemberNotNullWhen(true, nameof(Booking))]
    public bool Succeeded => Outcome == BookingOutcome.Success;

    public static BookClassResult Success(MemberBooking booking) => new(BookingOutcome.Success, booking, null, null);

    /// <summary>For <see cref="BookingFailure.MemberNotFound"/> and <see cref="BookingFailure.SessionNotFound"/>.</summary>
    public static BookClassResult NotFound(BookingFailure failure, string reason) => new(BookingOutcome.NotFound, null, reason, failure);

    /// <summary>For <see cref="BookingFailure.AlreadyBooked"/> and <see cref="BookingFailure.SessionFull"/>.</summary>
    public static BookClassResult Conflict(BookingFailure failure, string reason) => new(BookingOutcome.Conflict, null, reason, failure);

    /// <summary>
    /// For <see cref="BookingFailure.SessionCancelled"/>, <see cref="BookingFailure.SessionStarted"/> and
    /// <see cref="BookingFailure.NoActiveMembership"/>.
    /// </summary>
    public static BookClassResult RuleViolation(BookingFailure failure, string reason) =>
        new(BookingOutcome.RuleViolation, null, reason, failure);
}
