using System.ComponentModel.DataAnnotations;

namespace ChatApi.Web.Models;

public sealed record ChatMessageRequest([Required, MinLength(1), MaxLength(4000)] string Message);
