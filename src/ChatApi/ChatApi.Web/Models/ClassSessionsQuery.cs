using System.ComponentModel.DataAnnotations;

namespace ChatApi.Web.Models;

/// <summary>Query string of <c>GET /class-sessions</c>. Times are UTC with an offset.</summary>
public sealed record ClassSessionsQuery : IValidatableObject
{
    /// <summary>Inclusive lower bound on the session start. Defaults to now.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Exclusive upper bound on the session start.</summary>
    public DateTimeOffset? To { get; init; }

    [Range(1, int.MaxValue)]
    public int? GymClassId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From >= To)
        {
            yield return new ValidationResult("from must be earlier than to.", [nameof(From), nameof(To)]);
        }
    }
}
