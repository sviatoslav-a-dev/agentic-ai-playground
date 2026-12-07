namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>Filters for a member's bookings. The date bounds apply to the session start.</summary>
public sealed record MemberBookingsFilter
{
    /// <summary>The statuses to include. Empty means every status.</summary>
    public IReadOnlyCollection<BookingStatus> Statuses { get; init; } = [];

    /// <summary>Inclusive lower bound on the session start.</summary>
    public DateTimeOffset? StartDate { get; init; }

    /// <summary>Exclusive upper bound on the session start.</summary>
    public DateTimeOffset? EndDate { get; init; }
}
