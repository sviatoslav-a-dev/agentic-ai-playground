namespace ChatApi.DataAccess.Repositories.Models;

public enum AddBookingOutcome
{
    Added,

    /// <summary>The save failed because the member already holds a live (non-cancelled) booking for the session.</summary>
    DuplicateLiveBooking,
}
