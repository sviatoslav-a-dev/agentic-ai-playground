namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>The booking rule that failed, in the order ADR 0003 lists the rules.</summary>
public enum BookingFailure
{
    /// <summary>The member does not exist.</summary>
    MemberNotFound,

    /// <summary>The class session does not exist.</summary>
    SessionNotFound,

    /// <summary>The class session is cancelled.</summary>
    SessionCancelled,

    /// <summary>The class session has already started.</summary>
    SessionStarted,

    /// <summary>The member has no active membership on the session's UTC date.</summary>
    NoActiveMembership,

    /// <summary>The member already holds a live (not cancelled) booking for the session.</summary>
    AlreadyBooked,

    /// <summary>The session has no free place.</summary>
    SessionFull,
}
