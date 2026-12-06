using System.ComponentModel.DataAnnotations;

namespace ChatApi.Web.Models;

public sealed record CreateBookingRequest([Required, Range(1, int.MaxValue)] int? ClassSessionId);
