namespace ChatApi.DataAccess.Repositories.Models;

/// <summary>The result of <see cref="IBookingRepository.TryAddAsync"/>.</summary>
public sealed record AddBookingResult(AddBookingOutcome Outcome);
