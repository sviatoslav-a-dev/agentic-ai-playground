namespace ChatApi.BusinessLogic.Bookings.Models;

public enum BookingOutcome
{
    Success,

    /// <summary>The member or the class session does not exist.</summary>
    NotFound,

    /// <summary>The member already holds a live booking for the session, or the session is full.</summary>
    Conflict,

    /// <summary>A booking rule forbids the action, e.g. the session is cancelled or the member has no active membership.</summary>
    RuleViolation,
}
