namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>
/// The result of checking the booking rules without booking (R6): the outcome a booking attempt would have, and on
/// failure the rule that failed and a reason.
/// </summary>
public sealed record BookingCheckResult(BookingOutcome Outcome, BookingFailure? Failure, string? Reason)
{
    public bool Passed => Outcome == BookingOutcome.Success;

    public static BookingCheckResult Pass() => new(BookingOutcome.Success, null, null);

    public static BookingCheckResult Fail(BookingOutcome outcome, BookingFailure failure, string reason) =>
        new(outcome, failure, reason);
}
