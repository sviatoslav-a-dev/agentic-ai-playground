using System.ComponentModel.DataAnnotations;
using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;

namespace ChatApi.Web.Models;

/// <summary>Query string of <c>GET /members/{memberId}/bookings</c>. Dates filter on the session start, in UTC with an offset.</summary>
public sealed record MemberBookingsQuery : IValidatableObject
{
    /// <summary>Statuses to include; repeat the parameter for several. Empty means every status.</summary>
    public BookingStatus[] Statuses { get; init; } = [];

    /// <summary>Inclusive lower bound on the session start.</summary>
    public DateTimeOffset? StartDate { get; init; }

    /// <summary>Exclusive upper bound on the session start.</summary>
    public DateTimeOffset? EndDate { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate >= EndDate)
        {
            yield return new ValidationResult("startDate must be earlier than endDate.", [nameof(StartDate), nameof(EndDate)]);
        }
    }
}
