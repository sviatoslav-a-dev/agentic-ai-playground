namespace ChatApi.BusinessLogic.Bookings.Models;

/// <summary>
/// The BusinessLogic copy of the booking status, so callers never use the DataAccess enum (ADR 0002).
/// The names match the DataAccess enum; Mapster maps between them by name.
/// </summary>
public enum BookingStatus
{
    Booked,
    Cancelled,
    Attended,
    NoShow,
}
