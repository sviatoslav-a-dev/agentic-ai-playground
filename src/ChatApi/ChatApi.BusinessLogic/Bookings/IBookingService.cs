using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.BusinessLogic.Bookings;

/// <summary>
/// Reads and creates a member's bookings. The member id is a parameter, so callers decide where it comes from
/// (a route today, a token claim later; ADR 0003).
/// </summary>
public interface IBookingService
{
    /// <summary>Returns the member's bookings that match the filter, ordered by session start.</summary>
    Task<MemberBookingsResult> GetMemberBookingsAsync(int memberId, MemberBookingsFilter filter, CancellationToken ct = default);

    /// <summary>Books the member onto the class session if every booking rule allows it.</summary>
    Task<BookClassResult> BookClassAsync(int memberId, int classSessionId, CancellationToken ct = default);

    /// <summary>
    /// Checks every rule of <see cref="BookClassAsync"/>, in the same order, without booking, and returns the first
    /// that fails (R6).
    /// </summary>
    Task<BookingCheckResult> CheckBookingAsync(int memberId, int classSessionId, CancellationToken ct = default);
}
