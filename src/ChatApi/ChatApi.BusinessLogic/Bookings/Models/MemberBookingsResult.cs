namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>A member's bookings, or <see cref="BookingOutcome.NotFound"/> with a reason when the member does not exist.</summary>
public sealed record MemberBookingsResult(BookingOutcome Outcome, IReadOnlyList<MemberBooking> Bookings, string? Reason)
{
    public static MemberBookingsResult Success(IReadOnlyList<MemberBooking> bookings) => new(BookingOutcome.Success, bookings, null);

    public static MemberBookingsResult MemberNotFound(int memberId) => new(BookingOutcome.NotFound, [], $"Member {memberId} was not found.");
}
