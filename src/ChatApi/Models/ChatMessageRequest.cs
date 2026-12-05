using System.ComponentModel.DataAnnotations;

namespace ChatApi.Models;

public sealed record ChatMessageRequest([Required, MinLength(1), MaxLength(4000)] string Message);
