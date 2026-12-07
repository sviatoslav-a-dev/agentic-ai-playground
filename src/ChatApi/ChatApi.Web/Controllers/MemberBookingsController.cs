using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.Web.Models;
using MapsterMapper;
using Microsoft.AspNetCore.Mvc;

namespace ChatApi.Web.Controllers;

/// <summary>A member's bookings, addressed by member id until auth adds <c>/me</c> routes (ADR 0003).</summary>
[ApiController]
[Route("members/{memberId:int}/bookings")]
public sealed class MemberBookingsController(IBookingService bookingService, IMapper mapper) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MemberBookingResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<MemberBookingResponse>>> GetBookings(int memberId, [FromQuery] MemberBookingsQuery query, CancellationToken ct)
    {
        var filter = mapper.Map<MemberBookingsFilter>(query);
        var result = await bookingService.GetMemberBookingsAsync(memberId, filter, ct);

        if (result.Outcome == BookingOutcome.NotFound)
        {
            return Problem(detail: result.Reason, statusCode: StatusCodes.Status404NotFound);
        }

        return Ok(mapper.Map<List<MemberBookingResponse>>(result.Bookings));
    }

    [HttpPost]
    [ProducesResponseType<MemberBookingResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<MemberBookingResponse>> BookClass(int memberId, [FromBody] CreateBookingRequest request, CancellationToken ct)
    {
        // [Required] guarantees a value once model validation has passed.
        var result = await bookingService.BookClassAsync(memberId, request.ClassSessionId!.Value, ct);

        if (result.Succeeded)
        {
            // There is no GET-by-id endpoint yet, so the response has no Location header.
            return Created((string?)null, mapper.Map<MemberBookingResponse>(result.Booking));
        }

        var statusCode = result.Outcome switch
        {
            BookingOutcome.NotFound => StatusCodes.Status404NotFound,
            BookingOutcome.Conflict => StatusCodes.Status409Conflict,
            BookingOutcome.RuleViolation => StatusCodes.Status422UnprocessableEntity,
            _ => throw new InvalidOperationException($"Unexpected booking outcome {result.Outcome}."),
        };

        return Problem(detail: result.Reason, statusCode: statusCode);
    }
}
